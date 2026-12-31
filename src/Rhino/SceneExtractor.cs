using System;
using System.Collections.Generic;
using System.Drawing;
using SakiViewShot.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Render;

namespace SakiViewShot
{
    /// <summary>表示中のオブジェクトをレンダーメッシュに変換する。UI スレッドから呼ぶこと。</summary>
    internal static class SceneExtractor
    {
        private const int MaxBlockDepth = 32;

        public static string SourceOf(RhinoDoc doc) =>
            "rhino:" + (string.IsNullOrEmpty(doc.Path) ? "untitled-" + doc.RuntimeSerialNumber : doc.Path);

        public static List<SceneItem> Extract(RhinoDoc doc)
        {
            var items = new List<SceneItem>();
            var metres = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Meters);
            var settings = new ObjectEnumeratorSettings
            {
                NormalObjects = true,
                LockedObjects = true,
                HiddenObjects = false,
                ReferenceObjects = true,
                IncludeLights = false,
                IncludeGrips = false,
            };
            foreach (var obj in doc.Objects.GetObjectList(settings))
                Add(doc, items, obj, Transform.Identity, "", null, metres, 0);
            return items;
        }

        private static bool LayerVisible(RhinoDoc doc, RhinoObject obj)
        {
            var layer = doc.Layers[obj.Attributes.LayerIndex];
            while (layer != null)
            {
                if (!layer.IsVisible) return false;
                if (layer.ParentLayerId == Guid.Empty) break;
                layer = doc.Layers.FindId(layer.ParentLayerId);
            }
            return true;
        }

        private static void Add(RhinoDoc doc, List<SceneItem> items, RhinoObject obj, Transform xform,
            string path, RenderMaterial parentMaterial, double metres, int depth)
        {
            if (!obj.Attributes.Visible || !LayerVisible(doc, obj)) return;

            var material = obj.Attributes.MaterialSource == ObjectMaterialSource.MaterialFromParent && parentMaterial != null
                ? parentMaterial
                : obj.GetRenderMaterial(true);
            var key = path + obj.Id.ToString("N");

            if (obj is InstanceObject instance)
            {
                if (depth >= MaxBlockDepth) return;
                var inner = xform * instance.InstanceXform;
                foreach (var child in instance.InstanceDefinition.GetObjects())
                    Add(doc, items, child, inner, key + "/", material, metres, depth + 1);
                return;
            }

            var meshes = obj.GetMeshes(MeshType.Render);
            if (meshes == null || meshes.Length == 0)
            {
                obj.CreateMeshes(MeshType.Render, obj.GetRenderMeshParameters(), false);
                meshes = obj.GetMeshes(MeshType.Render);
            }
            if (meshes == null || meshes.Length == 0) return;   // 曲線・点・寸法など

            var positions = new List<float>();
            var normals = new List<float>();
            var indices = new List<int>();
            foreach (var source in meshes)
            {
                if (source == null) continue;
                using var mesh = source.DuplicateMesh();
                mesh.Transform(xform);
                mesh.Faces.ConvertQuadsToTriangles();
                if (mesh.Normals.Count != mesh.Vertices.Count) mesh.Normals.ComputeNormals();

                var offset = positions.Count / 3;
                for (var i = 0; i < mesh.Vertices.Count; i++)
                {
                    var p = mesh.Vertices[i];
                    Push(positions, CameraMath.ToYUp(p.X, p.Y, p.Z, metres));
                    var n = mesh.Normals[i];
                    Push(normals, CameraMath.ToYUp(n.X, n.Y, n.Z, 1.0));
                }
                for (var i = 0; i < mesh.Faces.Count; i++)
                {
                    var f = mesh.Faces[i];
                    indices.Add(offset + f.A);
                    indices.Add(offset + f.B);
                    indices.Add(offset + f.C);
                }
            }
            if (indices.Count == 0) return;

            // マテリアルの種類が変わったら別パーツとして送る(FormShot は最初の割り当てを保持するため)
            var id = material?.Id.ToString("N").Substring(0, 8) ?? "default";
            var name = string.IsNullOrEmpty(obj.Name) ? obj.ObjectType.ToString() : obj.Name;
            items.Add(new SceneItem(key + "@" + id, name, positions.ToArray(), normals.ToArray(),
                indices.ToArray(), Describe(material, id)));
        }

        private static void Push(List<float> list, double[] v)
        {
            list.Add((float)v[0]);
            list.Add((float)v[1]);
            list.Add((float)v[2]);
        }

        private static MaterialSpec Describe(RenderMaterial render, string id)
        {
            var fallback = new MaterialSpec("Rhino default", 0.8, 0.8, 0.8, 0, 0.5, 1, 0, 0, 0, false, 1.5);
            if (render == null) return fallback;
            // SVSMaterials で作ったマテリアルは、FormShot のプリセットを使う
            var preset = PresetLibrary.IdFromNote(render.Notes);
            if (preset != null) return fallback with { Name = render.Name + " [" + id + "]", Preset = preset };
            var m = render.ToMaterial(RenderTexture.TextureGeneration.Skip);
            if (m == null) return fallback;
            var name = render.Name + " [" + id + "]";

            var pbr = m.IsPhysicallyBased ? m.PhysicallyBased : null;
            if (pbr != null)
            {
                var c = pbr.BaseColor;
                var e = pbr.Emission;
                return new MaterialSpec(name, Linear(c.R), Linear(c.G), Linear(c.B),
                    pbr.Metallic, pbr.Roughness, pbr.Opacity,
                    Linear(e.R), Linear(e.G), Linear(e.B),
                    pbr.Opacity < 0.5, pbr.OpacityIOR,
                    pbr.Clearcoat, pbr.ClearcoatRoughness);
            }

            Color d = m.DiffuseColor;
            var glass = m.Transparency > 0.5;
            if (glass) d = m.TransparentColor;
            var roughness = 1.0 - Math.Clamp(m.Shine / Material.MaxShine, 0.0, 1.0);
            return new MaterialSpec(name, Linear(d.R / 255f), Linear(d.G / 255f), Linear(d.B / 255f),
                0, Math.Max(0.05, roughness), 1.0 - m.Transparency, 0, 0, 0, glass, m.IndexOfRefraction);
        }

        private static double Linear(float srgb) =>
            srgb <= 0.04045f ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
    }
}
