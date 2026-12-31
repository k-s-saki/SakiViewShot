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
            var floor = new OptionToggle(SakiViewShotPlugIn.Options.AutoFloor, "Off", "On");
            var gamma = new OptionToggle(SakiViewShotPlugIn.LinearOutput, "sRGB", "Linear");

            var autoStart = new OptionToggle(SakiViewShotPlugIn.Options.AutoStart, "Off", "On");
            var backendPath = SakiViewShotPlugIn.Options.BackendPath;

            var get = new GetOption();
            get.SetCommandPrompt("SakiViewShot の設定。Enter で確定");
            get.AcceptNothing(true);
            get.AddOptionInteger("Samples", ref samples);
            get.AddOptionToggle("Denoise", ref denoise);
            get.AddOptionToggle("AutoFloor", ref floor);
            get.AddOptionToggle("Output", ref gamma);
            get.AddOptionToggle("AutoStart", ref autoStart);
            var pathOption = get.AddOption("BackendPath");
            while (get.Get() == GetResult.Option)
                if (get.OptionIndex() == pathOption) backendPath = AskBackendPath(mode, backendPath);
            if (get.CommandResult() != Result.Success) return get.CommandResult();

            SakiViewShotPlugIn.Options.Samples = samples.CurrentValue;
            SakiViewShotPlugIn.Options.Denoise = denoise.CurrentValue;
            SakiViewShotPlugIn.Options.AutoFloor = floor.CurrentValue;
            SakiViewShotPlugIn.LinearOutput = gamma.CurrentValue;
            SakiViewShotPlugIn.Options.AutoStart = autoStart.CurrentValue;
            SakiViewShotPlugIn.Options.BackendPath = backendPath;
            PlugIn.Settings.SetBool("autoStart", autoStart.CurrentValue);
            PlugIn.Settings.SetString("backendPath", backendPath);
            PlugIn.Settings.SetInteger("samples", samples.CurrentValue);
            PlugIn.Settings.SetBool("denoise", denoise.CurrentValue);
            PlugIn.Settings.SetBool("autoFloor", floor.CurrentValue);
            PlugIn.Settings.SetBool("linearOutput", gamma.CurrentValue);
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
