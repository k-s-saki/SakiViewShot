using System;
using Rhino.Render;

namespace SakiViewShot
{
    public sealed class SakiViewShotDisplayModeInfo : RealtimeDisplayModeClassInfo
    {
        public override string Name => "SakiViewShot";
        public override Guid GUID => new Guid("edf9540c-6743-47c0-921c-c1268b0aba69");
        public override Type RealtimeDisplayModeType => typeof(SakiViewShotDisplayMode);
        public override bool DrawOpenGl => false;
    }
}
