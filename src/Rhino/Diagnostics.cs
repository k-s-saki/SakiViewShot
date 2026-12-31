using System;
using System.Runtime.InteropServices;
using SakiViewShot.Core;
using Rhino;
using Rhino.Runtime;

namespace SakiViewShot
{
    /// <summary>ログに、Rhino 全体の出来事(ファイルの開閉、例外、画面の応答)を記録する。</summary>
    internal static class Diagnostics
    {
        private static IntPtr _mainWindow;
        private static bool _hung;

        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr window);

        /// <summary>UI スレッドから 1 回だけ呼ぶ。ログが Off の間は何も書かれない。</summary>
        public static void Start()
        {
            _mainWindow = RhinoApp.MainWindowHandle();
            Log.Probe = CheckWindow;
            RhinoDoc.BeginOpenDocument += (s, e) => Log.Write("ドキュメント: 開き始め " + e.FileName);
            RhinoDoc.EndOpenDocument += (s, e) => Log.Write("ドキュメント: 読み込み完了 " + e.FileName);
            RhinoDoc.EndOpenDocumentInitialViewUpdate += (s, e) => Log.Write("ドキュメント: 最初の画面更新が完了");
            RhinoDoc.NewDocument += (s, e) => Log.Write("ドキュメント: 新規");
            RhinoDoc.CloseDocument += (s, e) => Log.Write("ドキュメント: 閉じる");
            RhinoApp.Closing += (s, e) => Log.Write("Rhino を終了");
            HostUtils.OnExceptionReport += (source, e) => Log.Write($"Rhino の例外報告 {source}: {e}");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("未処理の例外: " + e.ExceptionObject);
        }

        public static void Enable()
        {
            if (Log.Enabled) return;
            if (!Log.Start())
            {
                RhinoApp.WriteLine("SakiViewShot: ログを作れません: " + Log.Folder);
                return;
            }
            var options = SakiViewShotPlugIn.Options;
            Log.Write($"SakiViewShot {typeof(Diagnostics).Assembly.GetName().Version} / Rhino {RhinoApp.Version} / {Environment.OSVersion}");
            Log.Write($"Samples={options.Samples} Denoise={options.Denoise} Linear={SakiViewShotPlugIn.LinearOutput} " +
                $"AutoStart={options.AutoStart} BackendPath={options.BackendPath}");
        }

        // 監視スレッドから呼ぶ
        private static void CheckWindow()
        {
            var hung = IsHungAppWindow(_mainWindow);
            if (hung == _hung) return;
            _hung = hung;
            Log.Write(hung ? "*** Rhino の画面が応答していません" : "Rhino の画面の応答が戻りました");
        }
    }
}
