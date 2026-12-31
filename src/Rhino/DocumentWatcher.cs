using System;
using Rhino;
using Rhino.Commands;

namespace SakiViewShot
{
    /// <summary>ドキュメントが変わるたびに Version を進める。</summary>
    internal static class DocumentWatcher
    {
        public static int Version { get; private set; }
        public static DateTime ChangedAt { get; private set; }
        private static bool _started;

        public static void Touch()
        {
            Version++;
            ChangedAt = DateTime.UtcNow;
        }

        public static void Start()
        {
            if (_started) return;
            _started = true;
            RhinoDoc.AddRhinoObject += (s, e) => Touch();
            RhinoDoc.DeleteRhinoObject += (s, e) => Touch();
            RhinoDoc.UndeleteRhinoObject += (s, e) => Touch();
            RhinoDoc.ReplaceRhinoObject += (s, e) => Touch();
            RhinoDoc.ModifyObjectAttributes += (s, e) => Touch();
            RhinoDoc.LayerTableEvent += (s, e) => Touch();
            RhinoDoc.MaterialTableEvent += (s, e) => Touch();
            RhinoDoc.RenderMaterialsTableEvent += (s, e) => Touch();
            // マテリアルエディタでのテクスチャ変更
            Rhino.Render.RenderContent.ContentChanged += (s, e) => Touch();
            Rhino.Render.GroundPlane.Changed += (s, e) => Touch();
            RhinoDoc.DocumentPropertiesChanged += (s, e) => Touch();
            RhinoDoc.InstanceDefinitionTableEvent += (s, e) => Touch();
            RhinoDoc.EndOpenDocument += (s, e) => Touch();
            // Hide / Show / Undo などの取りこぼし対策。変化がなければ何も送られない
            Command.EndCommand += (s, e) => Touch();
        }
    }
}
