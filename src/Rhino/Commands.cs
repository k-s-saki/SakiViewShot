using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;

namespace FormShotRhino
{
    public sealed class FormShotOptionsCommand : Command
    {
        public override string EnglishName => "FormShotOptions";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var samples = new OptionInteger(FormShotPlugIn.Options.Samples, 1, 4096);
            var denoise = new OptionToggle(FormShotPlugIn.Options.Denoise, "Off", "On");
            var floor = new OptionToggle(FormShotPlugIn.Options.AutoFloor, "Off", "On");
            var gamma = new OptionToggle(FormShotPlugIn.LinearOutput, "sRGB", "Linear");

            var get = new GetOption();
            get.SetCommandPrompt("FormShot の設定。Enter で確定");
            get.AcceptNothing(true);
            get.AddOptionInteger("Samples", ref samples);
            get.AddOptionToggle("Denoise", ref denoise);
            get.AddOptionToggle("AutoFloor", ref floor);
            get.AddOptionToggle("Output", ref gamma);
            while (get.Get() == GetResult.Option) { }
            if (get.CommandResult() != Result.Success) return get.CommandResult();

            FormShotPlugIn.Options.Samples = samples.CurrentValue;
            FormShotPlugIn.Options.Denoise = denoise.CurrentValue;
            FormShotPlugIn.Options.AutoFloor = floor.CurrentValue;
            FormShotPlugIn.LinearOutput = gamma.CurrentValue;
            PlugIn.Settings.SetInteger("samples", samples.CurrentValue);
            PlugIn.Settings.SetBool("denoise", denoise.CurrentValue);
            PlugIn.Settings.SetBool("autoFloor", floor.CurrentValue);
            PlugIn.Settings.SetBool("linearOutput", gamma.CurrentValue);
            FormShotDisplayMode.ResyncAll();
            return Result.Success;
        }
    }

    public sealed class FormShotResyncCommand : Command
    {
        public override string EnglishName => "FormShotResync";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            FormShotDisplayMode.ResyncAll();
            return Result.Success;
        }
    }
}
