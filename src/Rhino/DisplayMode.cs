using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SakiViewShot.Core;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Render;

namespace SakiViewShot
{
    public sealed class SakiViewShotDisplayMode : RealtimeDisplayMode
    {
        // FormShot のドキュメントとレンダラーは 1 つなので、描画できるビューも 1 つ
        private static readonly List<SakiViewShotDisplayMode> Instances = new List<SakiViewShotDisplayMode>();

        private static int _created;

        private readonly int _number = ++_created;   // ログで区別するための番号
        private string _available;                   // 最後にログに書いた IsFrameBufferAvailable の状態
        private readonly object _lock = new object();
        private RenderSession _session;
        private RenderWindow _window;
        private RhinoDoc _doc;
        private CameraState _camera, _frameCamera;
        private int _width, _height, _samples, _sceneVersion;
        private bool _started, _completed, _forCapture, _failed;
        private string _status = "接続中";
        private DateTime _startTime;

        private bool IsOwner => _session != null;

        internal static void ResyncAll()
        {
            var owner = Instances.Find(i => i.IsOwner);
            if (owner == null) return;
            Log.Write(owner.Tag + "送り直し");
            owner.Release();
            owner.Activate();
        }

        /// <summary>最新の状態を送ってから保存する。SakiViewShot 表示のビューが無ければ false。</summary>
        internal static bool Save(string path, Action<string> done)
        {
            var owner = Instances.Find(i => i.IsOwner);
            if (owner == null) return false;
            owner.SendScene();
            owner._session.Save(path, done);
            return true;
        }

        public override bool StartRenderer(int w, int h, RhinoDoc doc, ViewInfo view, ViewportInfo viewportInfo,
            bool forCapture, RenderWindow renderWindow)
        {
            using var scope = Log.Scope(Tag + "StartRenderer");
            if (Log.Enabled)
                Log.Write($"{Tag}サイズ {w}x{h} キャプチャ={forCapture} ビュー={view.Name} 他の表示={Instances.Count} " +
                    $"ドキュメント={doc.RuntimeSerialNumber} 読み込み中={doc.IsOpening} 初期化中={doc.IsInitializing} " +
                    $"オブジェクト数={doc.Objects.Count} パス={doc.Path}");
            _doc = doc;
            _width = w;
            _height = h;
            _window = renderWindow;
            _forCapture = forCapture;
            _camera = CameraOf(viewportInfo);
            Log.Write(Tag + "カメラ " + Describe(_camera));
            renderWindow.SetSize(new Size(w, h));

            foreach (var other in Instances) other.Release();
            Instances.Add(this);
            Activate();
            _started = true;
            return true;
        }

        private void Activate()
        {
            using var scope = Log.Scope(Tag + "Activate");
            _failed = false;
            _completed = false;
            _startTime = DateTime.UtcNow;
            _session = new RenderSession(SakiViewShotPlugIn.Options, _width, _height, OnFrame, OnStatus);
            _session.SetCamera(_camera);
            SendScene();
            _session.Start();
            if (!_forCapture) RhinoApp.Idle += OnIdle;
        }

        private void Release()
        {
            if (_session == null) return;
            using var scope = Log.Scope(Tag + "Release");
            RhinoApp.Idle -= OnIdle;
            var session = _session;
            _session = null;
            session.Dispose();
        }

        private void SendScene()
        {
            _sceneVersion = DocumentWatcher.Version;
            _completed = false;
            using var scope = Log.Scope(Tag + "SendScene 版=" + _sceneVersion);
            var items = SceneExtractor.Extract(_doc);
            var ground = SceneExtractor.Ground(_doc, items);
            if (Log.Enabled)
                Log.Write($"{Tag}パーツ {items.Count} 頂点 {items.Sum(i => i.Positions.Length / 3)} " +
                    $"影を受ける床={ground.ShadowCatcher} 高さ={ground.Height:0.###}");
            _session.SetScene(SceneExtractor.SourceOf(_doc), items, ground);
        }

        private void OnIdle(object sender, EventArgs e)
        {
            if (_session == null || _sceneVersion == DocumentWatcher.Version) return;
            // ギズモ操作などで連続して変わる間は待つ
            if ((DateTime.UtcNow - DocumentWatcher.ChangedAt).TotalMilliseconds < 250) return;
            try { SendScene(); }
            catch (Exception ex)
            {
                Log.Write(Tag + "OnIdle: 例外 " + ex);
                RhinoApp.WriteLine("SakiViewShot: " + ex.Message);
            }
        }

        private CameraState CameraOf(ViewportInfo vp)
        {
            vp.GetFrustum(out var left, out var right, out var bottom, out var top, out var near, out _);
            var location = vp.CameraLocation;
            var direction = vp.CameraDirection;
            var up = vp.CameraUp;
            var metres = RhinoMath.UnitScale(_doc.ModelUnitSystem, UnitSystem.Meters);
            return CameraMath.FromFrustum(
                new[] { location.X, location.Y, location.Z },
                new[] { direction.X, direction.Y, direction.Z },
                new[] { up.X, up.Y, up.Z },
                location.DistanceTo(vp.TargetPoint),
                left, right, bottom, top, near, vp.IsParallelProjection, metres);
        }

        // ワーカースレッドから呼ばれる
        private void OnFrame(Frame frame)
        {
            using var stream = new MemoryStream(frame.Png);
            using var bitmap = new Bitmap(stream);
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var pixels = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            var stride = data.Stride;
            bitmap.UnlockBits(data);

            using var scope = Log.Scope(Tag + "画像の書き込み", quiet: true);
            lock (_lock)
            {
                if (_window == null)
                {
                    Log.Write(Tag + "画像を受け取ったが RenderWindow がない");
                    return;
                }
                var size = _window.Size();
                if (Log.Enabled)
                {
                    var brightness = Brightness(pixels);
                    Log.Write($"{Tag}画像 {bitmap.Width}x{bitmap.Height} → {size.Width}x{size.Height} " +
                        $"samples={frame.Samples} 完了={frame.Completed} 明るさ={brightness:0.0}" +
                        (brightness < 2 ? " *** 真っ黒" : ""));
                }
                var table = Table(SakiViewShotPlugIn.LinearOutput);
                using (var channel = _window.OpenChannel(RenderWindow.StandardChannels.RGBA))
                {
                    for (var y = 0; y < size.Height; y++)
                    {
                        var row = y * bitmap.Height / size.Height * stride;
                        for (var x = 0; x < size.Width; x++)
                        {
                            var i = row + x * bitmap.Width / size.Width * 4;   // BGRA
                            channel.SetValue(x, y, new Color4f(
                                table[pixels[i + 2]], table[pixels[i + 1]], table[pixels[i]], 1.0f));
                        }
                    }
                }
                _frameCamera = frame.Camera;
                _samples = frame.Samples;
                _completed = frame.Completed;
            }
            SignalRedraw();
        }

        private string Tag => $"表示#{_number} ";

        /// <summary>画素を間引いた明るさの平均 (0~255)。pixels は BGRA。</summary>
        private static double Brightness(byte[] pixels)
        {
            double sum = 0;
            var count = 0;
            for (var i = 0; i + 2 < pixels.Length; i += 4 * 97, count++)
                sum += (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3.0;
            return count == 0 ? 0 : sum / count;
        }

        private static string Describe(CameraState c) =>
            $"位置=({string.Join(", ", c.Position.Select(v => v.ToString("0.###")))}) " +
            $"注視点=({string.Join(", ", c.Target.Select(v => v.ToString("0.###")))}) " +
            $"焦点距離={c.FocalLengthMm:0.##} 平行={c.Orthographic}";

        private static float[] Table(bool linear)
        {
            var table = new float[256];
            for (var i = 0; i < 256; i++)
            {
                var v = i / 255.0;
                if (linear) v = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
                table[i] = (float)v;
            }
            return table;
        }

        private void OnStatus(string status)
        {
            if (status == _status) return;
            _status = status;
            Log.Write(Tag + "状態: " + status);
            if (status != "シーンを送信中" && status != "レンダリング中" && status != "FormShot を起動中")
            {
                _failed = true;
                RhinoApp.InvokeOnUiThread(new Action<string>(s => RhinoApp.WriteLine("SakiViewShot: " + s)), status);
            }
            SignalRedraw();
        }

        public override bool IsFrameBufferAvailable(ViewInfo view)
        {
            if (_frameCamera == null) return Available(false, "画像がまだない");
            // 画像の保存では、Rhino は画像があると答えた時点で書き出すので、完成まで false を返す
            if (_forCapture) return Available(_completed, "キャプチャ");
            if (!IsOwner) return Available(true, "別のビューで使用中");
            var camera = CameraOf(view.Viewport);
            if (!camera.NearlyEquals(_camera)) _completed = false;
            _camera = camera;
            _session.SetCamera(camera);
            // 視点操作中は false を返し、Rhino の通常描画を見せる
            var same = camera.NearlyEquals(_frameCamera);
            return Available(same, same ? "画像を表示" : "視点が画像と違う");
        }

        private bool Available(bool value, string reason)
        {
            if (!Log.Enabled) return value;
            var state = $"IsFrameBufferAvailable={value} ({reason})";
            if (state != _available) Log.Write(Tag + state);
            _available = state;
            return value;
        }

        public override bool OnRenderSizeChanged(int width, int height)
        {
            using var scope = Log.Scope(Tag + $"OnRenderSizeChanged {width}x{height}");
            lock (_lock)
            {
                _width = width;
                _height = height;
                _window?.SetSize(new Size(width, height));
                _frameCamera = null;
            }
            _completed = false;
            _session?.Resize(width, height);
            return true;
        }

        public override void ShutdownRenderer()
        {
            using var scope = Log.Scope(Tag + "ShutdownRenderer");
            Release();
            lock (_lock) _window = null;
            Instances.Remove(this);
            if (Instances.Count > 0 && !Instances.Exists(i => i.IsOwner))
                Instances[Instances.Count - 1].Activate();
        }

        public override void GetRenderSize(out int width, out int height)
        {
            width = _width;
            height = _height;
        }

        public override bool IsRendererStarted() => _started;
        public override bool IsCompleted() => _completed || (_forCapture && _failed);
        public override int LastRenderedPass() => _samples;
        public override int HudLastRenderedPass() => _samples;
        public override int HudMaximumPasses() => SakiViewShotPlugIn.Options.Samples;
        public override bool HudAllowEditMaxPasses() => false;
        public override bool HudShowMaxPasses() => true;
        public override bool HudShowPasses() => true;
        public override bool HudShowCustomStatusText() => true;
        public override string HudCustomStatusText() =>
            !IsOwner ? "別のビューで使用中" : _completed && _status == "レンダリング中" ? "レンダリング完了" : _status;
        public override string HudProductName() => "SakiViewShot";
        public override bool HudRendererLocked() => false;
        public override bool HudRendererPaused() => false;
        public override DateTime HudStartTime() => _startTime;
    }
}
