using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SakiViewShot.Core
{
    /// <summary>
    /// 原因調査用のログ(SVSOption の Log。既定は Off)。
    /// Rhino が固まったり強制終了されたりしても残るように、1 行ごとに書き出す。
    /// </summary>
    public static class Log
    {
        private const int KeptFiles = 20;
        private static readonly object Gate = new();
        private static readonly List<Span> OpenSpans = new();
        private static StreamWriter _writer;
        private static Timer _watchdog;

        public static bool Enabled => _writer != null;
        public static string FilePath { get; private set; }
        public static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SakiViewShot", "logs");

        /// <summary>監視スレッドから 1 秒ごとに呼ぶ。</summary>
        public static Action Probe { get; set; }

        /// <summary>ログを始める。始められなければ false。</summary>
        public static bool Start()
        {
            lock (Gate)
            {
                if (_writer != null) return true;
                try
                {
                    Directory.CreateDirectory(Folder);
                    foreach (var old in new DirectoryInfo(Folder).GetFiles("svs-*.log")
                        .OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeptFiles - 1))
                        try { old.Delete(); } catch (IOException) { /* 別の Rhino が使用中 */ }
                    FilePath = Path.Combine(Folder,
                        $"svs-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.log");
                    var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    _writer = new StreamWriter(stream, new UTF8Encoding(true)) { AutoFlush = true };
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    return false;
                }
                _watchdog = new Timer(_ => Watch(), null, 1000, 1000);
                return true;
            }
        }

        public static void Stop()
        {
            lock (Gate)
            {
                _watchdog?.Dispose();
                _watchdog = null;
                _writer?.Dispose();
                _writer = null;
                OpenSpans.Clear();
            }
        }

        public static void Write(string message)
        {
            if (_writer == null) return;
            lock (Gate)
            {
                try { _writer?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{Environment.CurrentManagedThreadId,3}] {message}"); }
                catch (IOException) { /* ログのせいで本体を止めない */ }
            }
        }

        /// <summary>
        /// 処理の開始と終了を記録する。終わらないときは監視スレッドが知らせる。
        /// quiet は回数の多い処理用で、0.5 秒以上かかったときだけ記録する。
        /// </summary>
        public static IDisposable Scope(string name, bool quiet = false)
        {
            if (_writer == null) return null;
            var span = new Span(name, quiet);
            lock (Gate) OpenSpans.Add(span);
            if (!quiet) Write("開始 " + name);
            return span;
        }

        private static void Watch()
        {
            try
            {
                List<Span> slow;
                lock (Gate) slow = OpenSpans.Where(s => s.Time.Elapsed.TotalSeconds >= s.ReportAt).ToList();
                foreach (var span in slow)
                {
                    Write($"*** 終わりません: {span.Name} が {span.Time.Elapsed.TotalSeconds:0} 秒経過(スレッド {span.Thread})");
                    span.ReportAt *= 4;
                }
                Probe?.Invoke();
            }
            catch (Exception e) { Write("監視: " + e.Message); }
        }

        private sealed class Span : IDisposable
        {
            public readonly string Name;
            public readonly int Thread = Environment.CurrentManagedThreadId;
            public readonly Stopwatch Time = Stopwatch.StartNew();
            public double ReportAt = 5;
            private readonly bool _quiet;

            public Span(string name, bool quiet) { Name = name; _quiet = quiet; }

            public void Dispose()
            {
                lock (Gate) OpenSpans.Remove(this);
                if (!_quiet || Time.ElapsedMilliseconds >= 500) Write($"終了 {Name} ({Time.ElapsedMilliseconds} ms)");
            }
        }
    }
}
