using System.Runtime.InteropServices;
using SakiViewShot.Core;
using Rhino.PlugIns;

// Rhino がプラグインを識別する ID
[assembly: Guid("da44c204-984a-49cb-8fad-c40e49f0bf63")]
// Rhino の PlugInManager に出る組織名
[assembly: PlugInDescription(DescriptionType.Organization, "SAKIWAI Inc.")]

namespace SakiViewShot
{
    public sealed class SakiViewShotPlugIn : PlugIn
    {
        /// <summary>全ビュー共通の設定(SVSOption コマンドで変更)。</summary>
        internal static readonly SessionOptions Options = new SessionOptions();
        internal static bool LinearOutput;

        // 起動時に読み込まないと、表示モードがメニューに出ない
        public override PlugInLoadTime LoadTime => PlugInLoadTime.AtStartup;

        protected override LoadReturnCode OnLoad(ref string errorMessage)
        {
            Options.Samples = Settings.GetInteger("samples", 128);
            Options.Denoise = Settings.GetBool("denoise", true);
            LinearOutput = Settings.GetBool("linearOutput", true);
            Options.AutoStart = Settings.GetBool("autoStart", true);
            Options.BackendPath = Settings.GetString("backendPath", "");
            Diagnostics.Start();
            if (Settings.GetBool("log", false)) Diagnostics.Enable();
            DocumentWatcher.Start();
            return LoadReturnCode.Success;
        }
    }
}
