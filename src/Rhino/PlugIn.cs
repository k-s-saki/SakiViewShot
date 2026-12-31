using System.Runtime.InteropServices;
using FormShotRhino.Core;
using Rhino.PlugIns;

// Rhino がプラグインを識別する ID
[assembly: Guid("da44c204-984a-49cb-8fad-c40e49f0bf63")]

namespace FormShotRhino
{
    public sealed class FormShotPlugIn : PlugIn
    {
        /// <summary>全ビュー共通の設定(FormShotOptions コマンドで変更)。</summary>
        internal static readonly SessionOptions Options = new SessionOptions();
        internal static bool LinearOutput;

        // 起動時に読み込まないと、表示モードがメニューに出ない
        public override PlugInLoadTime LoadTime => PlugInLoadTime.AtStartup;

        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            Options.Samples = Settings.GetInteger("samples", 128);
            Options.Denoise = Settings.GetBool("denoise", true);
            Options.AutoFloor = Settings.GetBool("autoFloor", true);
            LinearOutput = Settings.GetBool("linearOutput", false);
            DocumentWatcher.Start();
            return LoadReturnCode.Success;
        }
    }
}
