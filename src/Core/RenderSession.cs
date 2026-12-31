using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;

namespace SakiViewShot.Core
{
    public sealed class SessionOptions
    {
        public int Samples { get; set; } = 128;
        public bool Denoise { get; set; } = true;
        /// <summary>FormShot の床をモデルの最下点に合わせる。</summary>
        public bool AutoFloor { get; set; } = true;
        /// <summary>FormShot が動いていなければ画面なしで起動する(BackendPath の指定が必要)。</summary>
        public bool AutoStart { get; set; } = true;
        /// <summary>formshot-engine-backend.exe の場所。</summary>
        public string BackendPath { get; set; } = "";

        private volatile EnvironmentSpec _environment;
        /// <summary>SVSEnvironment で送る背景・環境など。null なら FormShot 側の設定に触れない。</summary>
        public EnvironmentSpec Environment { get => _environment; set => _environment = value; }
    }

    /// <summary>
    /// 1 本のワーカースレッドで FormShot と通信する。公開メソッドは呼び出し側をブロックしない。
    /// </summary>
    public sealed class RenderSession : IDisposable
    {
        private readonly object _lock = new();
        private readonly AutoResetEvent _wake = new(false);
        private readonly Thread _thread;
        private readonly SessionOptions _options;
        private readonly Action<Frame> _onFrame;
        private readonly Action<string> _onStatus;
        private volatile bool _stop;
        private bool _connected;

        private (string Source, IReadOnlyList<SceneItem> Items, GroundSpec Ground)? _scene;
        private CameraState _camera;
        private int _width, _height;
        private bool _sceneDirty, _cameraDirty, _sizeDirty;
        private (string Path, Action<string> Done)? _save;

        public RenderSession(SessionOptions options, int width, int height, Action<Frame> onFrame, Action<string> onStatus)
        {
            _options = options;
            _width = width;
            _height = height;
            _onFrame = onFrame;
            _onStatus = onStatus;
            _thread = new Thread(Run) { IsBackground = true, Name = "FormShot session" };
        }

        public void Start() => _thread.Start();

        public void SetScene(string source, IReadOnlyList<SceneItem> items, GroundSpec ground = null)
        {
            lock (_lock) { _scene = (source, items, ground); _sceneDirty = true; }
            _wake.Set();
        }

        public void SetCamera(CameraState camera)
        {
            lock (_lock)
            {
                if (camera.NearlyEquals(_camera)) return;
                _camera = camera;
                _cameraDirty = true;
            }
            _wake.Set();
        }

        /// <summary>
        /// 送信待ちの内容を反映してから、FormShot のドキュメントを .fshot に保存する。
        /// done はワーカースレッドから呼ぶ。引数は失敗の理由で、成功なら null。
        /// </summary>
        public void Save(string path, Action<string> done)
        {
            lock (_lock) _save = (path, done);
            _wake.Set();
        }

        public void Resize(int width, int height)
        {
            lock (_lock) { _width = width; _height = height; _sizeDirty = true; }
            _wake.Set();
        }

        private void Run()
        {
            while (!_stop)
            {
                try { Serve(); }
                catch (IOException) when (_connected && !_stop)
                {
                    // SVSOpenApp などで相手が入れ替わった。一度は黙って接続し直し、失敗したら知らせる
                    Log.Write("接続が切れたので、つなぎ直します");
                    _connected = false;
                    _wake.WaitOne(2000);
                }
                catch (Exception e)
                {
                    if (_stop) break;
                    Log.Write("通信スレッドの例外: " + e);
                    _onStatus(e.Message);
                    _wake.WaitOne(2000);
                }
            }
        }

        private void Serve()
        {
            if (_options.AutoStart) FormShotBackend.Ensure(_options.BackendPath, _onStatus, () => _stop);
            if (_stop) return;
            using var client = FormShotClient.Connect();
            Log.Write("FormShot に接続");
            _connected = true;
            var planner = new SyncPlanner();
            var protocol = 1;
            string source = null;
            CameraState applied = null;
            (long Job, int Samples, bool Done) last = (-1, -1, false);
            // render.start に FormShot が返したサイズと、その時刻
            (int Width, int Height) size = (0, 0);
            var startedAt = DateTime.MinValue;
            EnvironmentSpec environment = null;   // この接続で適用済みのもの
            GroundSpec ground = null;
            lock (_lock) { _sizeDirty = true; _sceneDirty = _scene != null; _cameraDirty = _camera != null; }

            while (!_stop)
            {
                (string Source, IReadOnlyList<SceneItem> Items, GroundSpec Ground)? scene = null;
                CameraState camera = null;
                int width, height;
                bool resize;
                (string Path, Action<string> Done)? save;
                lock (_lock)
                {
                    save = _save;
                    _save = null;
                    if (_sceneDirty) scene = _scene;
                    if (_cameraDirty) camera = _camera;
                    width = _width;
                    height = _height;
                    resize = _sizeDirty;
                    _sceneDirty = _cameraDirty = _sizeDirty = false;
                }

                if (scene is { } s)
                {
                    _onStatus("シーンを送信中");
                    if (source != s.Source)
                    {
                        source = s.Source;
                        planner.Reset();
                        var hello = client.Call("link.hello", new JsonObject
                        { ["source"] = source, ["client"] = "Rhino", ["protocol"] = 2 });
                        protocol = (int?)hello["protocol"] ?? 1;
                        HideOtherRhinoLinks(client, planner, source);
                    }
                    else if (planner.HasSent)
                    {
                        // FormShot で New / Open された場合はグループが無くなるので全部送り直す
                        var status = client.Call("link.status", new JsonObject { ["source"] = source });
                        if (!(status["links"] as JsonArray).Any(l => l["group"] != null))
                        {
                            planner.Reset();
                            environment = null;
                            ground = null;
                            lock (_lock) camera = _camera;   // 新しいドキュメントはカメラも初期値
                            resize = true;
                        }
                    }
                    Sync(client, planner, source, s.Items, protocol >= 2, s.Ground == null);
                    if (s.Ground != null && s.Ground != ground)
                    {
                        ground = s.Ground;
                        client.Command("ground.set", new JsonObject
                        {
                            ["values"] = new JsonObject
                            { ["shadow_catcher"] = ground.ShadowCatcher, ["height"] = ground.Height },
                        });
                    }
                }

                var wanted = _options.Environment;
                if (source != null && !ReferenceEquals(wanted, environment))
                {
                    environment = wanted;
                    if (wanted != null)
                    {
                        try { wanted.Apply(client); }
                        catch (FormShotException e) { _onStatus("環境を適用できません: " + e.Message); }
                        resize = true;
                    }
                }

                if (camera != null)
                {
                    Apply(client, camera);
                    applied = camera;
                    last = (-1, -1, false);
                }

                if (save is { } target)
                {
                    try
                    {
                        client.Command("file.save", new JsonObject { ["path"] = target.Path });
                        target.Done(null);
                    }
                    catch (FormShotException e) { target.Done(e.Message); }
                }

                if (resize)
                {
                    var started = client.Command("render.start", new JsonObject
                    { ["width"] = width, ["height"] = height, ["samples"] = _options.Samples, ["preview"] = true });
                    size = ((int)started["width"], (int)started["height"]);
                    startedAt = DateTime.UtcNow;
                    Log.Write($"render.start {width}x{height} → {size.Width}x{size.Height}");
                    last = (-1, -1, false);
                }

                var state = client.Command("render.status");
                var now = (Job: (long)state["job"], Samples: (int)state["samples"], Done: (string)state["state"] == "converged");
                // FormShot 側が別のサイズで描画を始め直すことがある。その画像は縦横比が崩れるので、指定し直す
                if (((int)state["width"], (int)state["height"]) != size)
                {
                    if ((DateTime.UtcNow - startedAt).TotalMilliseconds > 500)
                    {
                        Log.Write($"FormShot の描画サイズが違う: {(int)state["width"]}x{(int)state["height"]}。指定し直します");
                        lock (_lock) _sizeDirty = true;
                    }
                }
                else if (now != last && now.Samples > 0 && applied != null)
                {
                    var reply = client.Command("render.frame",
                        new JsonObject { ["denoise"] = now.Done && _options.Denoise });
                    var png = reply["png_base64"] is { } data ? Convert.FromBase64String((string)data) : null;
                    // 状態の確認後に始め直された場合に備えて、画像そのもののサイズも見る
                    if (png != null && PngSize(png) == size)
                    {
                        _onFrame(new Frame(png, (int)reply["samples"], now.Done, applied));
                        last = now;
                    }
                }
                _wake.WaitOne(now.Done ? 250 : 60);
            }

            try { client.Command("render.stop"); } catch { /* 終了処理中 */ }
            Log.Write("通信スレッドを終了");
        }

        /// <summary>PNG の IHDR にある幅と高さ(ビッグエンディアン)。</summary>
        private static (int Width, int Height) PngSize(byte[] png) =>
            (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

        private static void HideOtherRhinoLinks(FormShotClient client, SyncPlanner planner, string source)
        {
            var status = client.Call("link.status");
            foreach (var link in (status["links"] as JsonArray).ToList())
            {
                var other = (string)link["source"];
                if (other == source || !other.StartsWith("rhino:", StringComparison.Ordinal)) continue;
                client.Call("link.sync", new JsonObject
                { ["source"] = other, ["txn"] = planner.NextTxn(), ["complete"] = true, ["upserts"] = new JsonArray() });
            }
        }

        private void Sync(FormShotClient client, SyncPlanner planner, string source,
            IReadOnlyList<SceneItem> items, bool clientMaterials, bool autoFloor)
        {
            var plan = planner.Build(source, items, clientMaterials);
            foreach (var warning in plan.Warnings) _onStatus(warning);
            var rewrites = clientMaterials && plan.Requests.Any(r =>
                (r["upserts"] as JsonArray).Any(u => u["material"] != null));
            var ours = items.Where(i => i.Material.Preset == null).Select(i => i.Material.Name).ToHashSet();
            // FormShot は手を加えられたマテリアルを書き換えなくなるので、送る前にフィルタを元に戻す
            if (rewrites) SetTextureFilter(client, ours, "bilinear", "trilinear");
            try
            {
                foreach (var request in plan.Requests) client.Call("link.sync", request);
            }
            catch (FormShotException e) when (e.Message.Contains("material preset"))
            {
                // FormShot に無いプリセットがあると全体が失敗するので、プリセット指定を外して送る
                _onStatus("プリセットを適用できません: " + e.Message);
                var plain = items.Select(i => i with { Material = i.Material with { Preset = null } }).ToList();
                plan = planner.Build(source, plain, clientMaterials);
                foreach (var request in plan.Requests) client.Call("link.sync", request);
            }
            catch (FormShotException e) when (e.Message.Contains("texture"))
            {
                // 読めない画像があると全体が失敗するので、テクスチャを外して送る
                _onStatus("テクスチャを適用できません: " + e.Message);
                var plain = items.Select(i => i with { Material = i.Material with { Textures = null } }).ToList();
                plan = planner.Build(source, plain, clientMaterials);
                foreach (var request in plan.Requests) client.Call("link.sync", request);
            }
            planner.Commit(plan);
            // 初期設定の trilinear は、離れて見るとテクスチャの模様が平均化されて消える
            if (rewrites) SetTextureFilter(client, ours, "trilinear", "bilinear");

            if (autoFloor && _options.AutoFloor && plan.Requests.Count > 0 && items.Count > 0)
            {
                var floor = float.MaxValue;
                foreach (var item in items)
                    for (var i = 1; i < item.Positions.Length; i += 3)
                        floor = Math.Min(floor, item.Positions[i]);
                client.Command("ground.set",
                    new JsonObject { ["values"] = new JsonObject { ["height"] = (double)floor } });
            }
            _onStatus("レンダリング中");
        }

        private static void SetTextureFilter(FormShotClient client, HashSet<string> names, string from, string to)
        {
            foreach (var material in client.Command("scene.summary")["materials"] as JsonArray)
            {
                if (!names.Contains((string)material["name"])) continue;
                var key = (string)material["key"];
                if (client.Command("material.get", new JsonObject { ["key"] = key })["material"]["slots"]
                    is not JsonObject slots) continue;
                foreach (var slot in slots.Where(s => (string)s.Value["filter"] == from).ToList())
                    client.Command("material.set_slot", new JsonObject
                    { ["key"] = key, ["input"] = slot.Key, ["slot"] = new JsonObject { ["filter"] = to } });
            }
        }

        private static void Apply(FormShotClient client, CameraState c)
        {
            static JsonArray V(double[] v) => new(v[0], v[1], v[2]);
            var index = (int)client.Command("camera.get")["index"];
            var values = new JsonObject
            {
                ["position"] = V(c.Position),
                ["target"] = V(c.Target),
                ["up"] = V(c.Up),
                ["sensor_width_mm"] = CameraState.SensorWidthMm,
                ["focal_length_mm"] = c.FocalLengthMm,
                ["projection"] = c.Orthographic ? "orthographic"
                    : Math.Abs(c.ShiftX) > 1e-6 || Math.Abs(c.ShiftY) > 1e-6 ? "shifted_perspective" : "perspective",
                ["shift_x"] = c.ShiftX,
                ["shift_y"] = c.ShiftY,
            };
            if (c.Orthographic) values["ortho_height"] = c.OrthoHeight;
            client.Command("camera.set", new JsonObject { ["index"] = index, ["values"] = values });
        }

        public void Dispose()
        {
            _stop = true;
            _wake.Set();
            if (_thread.IsAlive && !_thread.Join(3000))
                Log.Write("*** 通信スレッドが 3 秒以内に終わりません");
        }
    }
}
