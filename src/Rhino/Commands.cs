using System;
using System.Collections.Generic;
using System.IO;
using SakiViewShot.Core;
using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;

namespace SakiViewShot
{
    public sealed class SakiViewShotOptionsCommand : Command
    {
        public override string EnglishName => "SVSOption";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var samples = new OptionInteger(SakiViewShotPlugIn.Options.Samples, 1, 4096);
            var denoise = new OptionToggle(SakiViewShotPlugIn.Options.Denoise, "Off", "On");
            var gamma = new OptionToggle(SakiViewShotPlugIn.LinearOutput, "sRGB", "Linear");

            var autoStart = new OptionToggle(SakiViewShotPlugIn.Options.AutoStart, "Off", "On");
            var backendPath = SakiViewShotPlugIn.Options.BackendPath;

            var log = new OptionToggle(Log.Enabled, "Off", "On");

            var get = new GetOption();
            get.SetCommandPrompt("SakiViewShot の設定。Enter で確定");
            get.AcceptNothing(true);
            get.AddOptionInteger("Samples", ref samples);
            get.AddOptionToggle("Denoise", ref denoise);
            get.AddOptionToggle("Output", ref gamma);
            get.AddOptionToggle("AutoStart", ref autoStart);
            var pathOption = get.AddOption("BackendPath");
            get.AddOptionToggle("Log", ref log);
            while (get.Get() == GetResult.Option)
                if (get.OptionIndex() == pathOption) backendPath = AskBackendPath(mode, backendPath);
            if (get.CommandResult() != Result.Success) return get.CommandResult();

            SakiViewShotPlugIn.Options.Samples = samples.CurrentValue;
            SakiViewShotPlugIn.Options.Denoise = denoise.CurrentValue;
            SakiViewShotPlugIn.LinearOutput = gamma.CurrentValue;
            SakiViewShotPlugIn.Options.AutoStart = autoStart.CurrentValue;
            SakiViewShotPlugIn.Options.BackendPath = backendPath;
            PlugIn.Settings.SetBool("autoStart", autoStart.CurrentValue);
            PlugIn.Settings.SetString("backendPath", backendPath);
            PlugIn.Settings.SetInteger("samples", samples.CurrentValue);
            PlugIn.Settings.SetBool("denoise", denoise.CurrentValue);
            PlugIn.Settings.SetBool("linearOutput", gamma.CurrentValue);
            PlugIn.Settings.SetBool("log", log.CurrentValue);
            if (log.CurrentValue)
            {
                Diagnostics.Enable();
                if (Log.Enabled) RhinoApp.WriteLine("SakiViewShot: ログを記録します: " + Log.FilePath);
            }
            else Log.Stop();
            SakiViewShotDisplayMode.ResyncAll();
            return Result.Success;
        }

        private static string AskBackendPath(RunMode mode, string current)
        {
            if (mode == RunMode.Interactive)
            {
                var dialog = new Rhino.UI.OpenFileDialog
                {
                    Title = "formshot-engine-backend.exe を選んでください",
                    Filter = "formshot-engine-backend.exe|formshot-engine-backend.exe",
                };
                return dialog.ShowOpenDialog() ? dialog.FileName : current;
            }
            var get = new GetString();
            get.SetCommandPrompt("formshot-engine-backend.exe のパス");
            return get.Get() == GetResult.String ? get.StringResult().Trim('"') : current;
        }
    }

    public sealed class SakiViewShotOpenAppCommand : Command
    {
        public override string EnglishName => "SVSOpenApp";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            RhinoApp.WriteLine("SakiViewShot: " + FormShotBackend.OpenApp(SakiViewShotPlugIn.Options.BackendPath));
            return Result.Success;
        }
    }

    /// <summary>FormShot のドキュメントを .fshot に保存する。FormShot アプリで続きを調整できる。</summary>
    public sealed class SakiViewShotSaveCommand : Command
    {
        public override string EnglishName => "SVSSave";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var name = string.IsNullOrEmpty(doc.Path) ? "Untitled" : Path.GetFileNameWithoutExtension(doc.Path);
            var path = "";
            if (mode == RunMode.Interactive)
            {
                var dialog = new Rhino.UI.SaveFileDialog
                {
                    Title = "FormShot のドキュメントを保存",
                    Filter = "FormShot (*.fshot)|*.fshot",
                    DefaultExt = "fshot",
                    FileName = name + ".fshot",
                };
                if (!string.IsNullOrEmpty(doc.Path)) dialog.InitialDirectory = Path.GetDirectoryName(doc.Path);
                if (!dialog.ShowSaveDialog()) return Result.Cancel;
                path = dialog.FileName;
            }
            else
            {
                var result = Rhino.Input.RhinoGet.GetString("保存する .fshot のパス", false, ref path);
                if (result != Result.Success) return result;
            }
            path = path.Trim().Trim('"');
            if (!path.EndsWith(".fshot", StringComparison.OrdinalIgnoreCase)) path += ".fshot";
            path = Path.GetFullPath(path);

            var started = SakiViewShotDisplayMode.Save(path, error => RhinoApp.InvokeOnUiThread(new Action(() =>
                RhinoApp.WriteLine(error == null
                    ? "SakiViewShot: 保存しました: " + path
                    : "SakiViewShot: 保存できません: " + error))));
            if (!started)
            {
                RhinoApp.WriteLine("SakiViewShot: ビューの表示モードを SakiViewShot にしてから実行してください");
                return Result.Failure;
            }
            return Result.Success;
        }
    }

    /// <summary>Rhino の背景・環境・地面・太陽・ライトを FormShot に送る。</summary>
    public sealed class SakiViewShotEnvironmentCommand : Command
    {
        public override string EnglishName => "SVSEnvironment";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var get = new GetOption();
            get.SetCommandPrompt("Rhino の環境を送る。Enter で送信");
            get.AcceptNothing(true);
            var studio = get.AddOption("Studio");
            var result = get.Get();
            if (get.CommandResult() != Result.Success) return get.CommandResult();

            if (result == GetResult.Option && get.OptionIndex() == studio)
            {
                SakiViewShotPlugIn.Options.Environment = EnvironmentSpec.Studio;
                RhinoApp.WriteLine("SakiViewShot: FormShot の標準スタジオに戻します");
                return Result.Success;
            }

            var report = new List<string>();
            SakiViewShotPlugIn.Options.Environment =
                EnvironmentExtractor.Extract(doc, doc.Views.ActiveView?.ActiveViewport, report);
            foreach (var line in report) RhinoApp.WriteLine("SakiViewShot: " + line);
            return Result.Success;
        }
    }

    /// <summary>FormShot のプリセットを、オブジェクトにドロップできる Rhino のマテリアルファイルにする。</summary>
    public sealed class SakiViewShotMaterialsCommand : Command
    {
        public override string EnglishName => "SVSMaterials";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var library = PresetLibrary.FolderFor(SakiViewShotPlugIn.Options.BackendPath);
            if (library == null || !Directory.Exists(library))
            {
                RhinoApp.WriteLine("SakiViewShot: プリセットが見つかりません。SVSOption の BackendPath を指定してください");
                return Result.Failure;
            }

            var root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SakiViewShot Materials");
            var count = PresetLibrary.Export(library, root);
            RhinoApp.WriteLine($"SakiViewShot: {count} 個のマテリアルを作りました: {root}");
            return Result.Success;
        }
    }

    public sealed class SakiViewShotResyncCommand : Command
    {
        public override string EnglishName => "SVSResync";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            SakiViewShotDisplayMode.ResyncAll();
            return Result.Success;
        }
    }
}
