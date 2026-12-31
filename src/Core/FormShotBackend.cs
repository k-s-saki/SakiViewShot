using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading;

namespace SakiViewShot.Core
{
    /// <summary>
    /// 画面なしの FormShot (formshot-engine-backend) の起動と停止。
    /// FormShot のデータフォルダーを使えるエンジンは 1 つだけなので、アプリが動いていれば起動しない。
    /// </summary>
    public static class FormShotBackend
    {
        private const string BackendProcess = "formshot-engine-backend";
        private const string AppProcess = "FormShot";
        private const string MutexName = @"Local\SakiViewShot.Backend";
        private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

        private static DateTime _failedAt;
        private static string _failure;

        /// <summary>接続できる FormShot が無ければ起動して、接続できるまで待つ。呼び出し側をブロックする。</summary>
        public static void Ensure(string backendPath, Action<string> onStarting, Func<bool> cancelled)
        {
            if (IsReady()) return;
            using var scope = Log.Scope("FormShot の起動と接続待ち");
            Locked(cancelled, () =>
            {
                if (IsReady()) return;   // 待っている間に他の Rhino が起動した

                Process started = null;
                if (!IsRunning(AppProcess))
                {
                    if (string.IsNullOrEmpty(backendPath))
                        throw new FormShotException("not_running",
                            "FormShot が起動していません(SVSOption の BackendPath を指定すると自動で起動します)");
                    if (!File.Exists(backendPath))
                        throw new FormShotException("not_found", "BackendPath がありません: " + backendPath);
                    if (_failure != null && DateTime.UtcNow - _failedAt < RetryInterval)
                        throw new FormShotException("start_failed", _failure);
                    onStarting?.Invoke("FormShot を起動中");
                    started = Start(backendPath);
                }
                else onStarting?.Invoke("FormShot を起動中");

                var waited = Stopwatch.StartNew();
                while (!cancelled())
                {
                    if (IsReady()) { _failure = null; return; }
                    var exited = started != null && started.HasExited;
                    if (exited || waited.Elapsed > StartTimeout)
                    {
                        _failedAt = DateTime.UtcNow;
                        _failure = exited
                            ? $"FormShot を起動できません(終了コード {started.ExitCode}。ログは ユーザーフォルダーの FormShot\\Logs)"
                            : "FormShot の起動を待ちましたが接続できません";
                        throw new FormShotException("start_failed", _failure);
                    }
                    Thread.Sleep(250);
                }
            });
        }

        /// <summary>
        /// 画面なしのエンジンを止めて、FormShot アプリを開く。エンジンが持つシーンは失われるが、Rhino から送り直される。
        /// </summary>
        public static string OpenApp(string backendPath)
        {
            if (IsRunning(AppProcess)) return "FormShot はすでに起動しています";
            var app = string.IsNullOrEmpty(backendPath) ? null
                : Path.Combine(Path.GetDirectoryName(backendPath), AppProcess + ".exe");
            if (app == null || !File.Exists(app))
                return "FormShot.exe が見つかりません。SVSOption の BackendPath を確認してください";

            Locked(() => false, () =>
            {
                using (var engine = ServiceProcess())
                {
                    if (engine != null && engine.ProcessName == BackendProcess)
                    {
                        engine.Kill();
                        engine.WaitForExit(5000);
                    }
                }
                // アプリのプロセスができてから排他を解くので、描画中のセッションがエンジンを起動し直すことはない
                Process.Start(new ProcessStartInfo(app) { UseShellExecute = true })?.Dispose();
            });
            return "FormShot を開きます";
        }

        private static Process Start(string path)
        {
            var info = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(path),
            };
            // FormShot アプリが使う内部の指定。指定したプロセスが終わるとエンジンも終了する。
            // 指定しないと FormShot.exe を開いて終了する
            info.Environment["FORMSHOT_PARENT_PID"] = Environment.ProcessId.ToString();
            var process = Process.Start(info);
            Log.Write($"画面なしのエンジンを起動 pid={process.Id}");
            process.ErrorDataReceived += (s, e) => { if (e.Data != null) Log.Write("エンジン: " + e.Data); };
            // 出力を読み捨てないと、パイプが詰まってエンジンが止まる
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return process;
        }

        private static void Locked(Func<bool> cancelled, Action action)
        {
            using var mutex = new Mutex(false, MutexName);
            while (true)
            {
                try { if (mutex.WaitOne(250)) break; }
                catch (AbandonedMutexException) { break; }
                if (cancelled()) return;
            }
            try { action(); }
            finally { mutex.ReleaseMutex(); }
        }

        private static bool IsRunning(string name)
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            return processes.Length > 0;
        }

        /// <summary>scripting.json が指すプロセス。無ければ null(前回のファイルが残っている場合など)。</summary>
        private static Process ServiceProcess()
        {
            try
            {
                var info = JsonNode.Parse(File.ReadAllText(FormShotClient.DiscoveryPath()));
                return Process.GetProcessById((int)info["pid"]);
            }
            catch (Exception) { return null; }
        }

        private static bool IsReady()
        {
            using var process = ServiceProcess();
            if (process == null) return false;
            try
            {
                var info = JsonNode.Parse(File.ReadAllText(FormShotClient.DiscoveryPath()));
                using var tcp = new TcpClient();
                tcp.Connect("127.0.0.1", (int)info["port"]);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
