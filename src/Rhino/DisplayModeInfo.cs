using System;
using Rhino.Render;

namespace FormShotRhino
{
    public sealed class FormShotDisplayModeInfo : RealtimeDisplayModeClassInfo
    {
        public override string Name => "FormShot";
        public override Guid GUID => new Guid("a1c79b88-bf54-4400-b420-1a6639d76e36");
        public override Type RealtimeDisplayModeType => typeof(FormShotDisplayMode);
        public override bool DrawOpenGl => false;
    }
}
