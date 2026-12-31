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
            {
                // メッシュ作成などで止まったときに、どのオブジェクトかが分かるようにする
                using var scope = Log.Enabled
                    ? Log.Scope($"オブジェクト {obj.ObjectType} {obj.Id}", quiet: true) : null;
                Add(doc, items, obj, Transform.Identity, "", null, metres, 0);
            }
            return items;
        }

        /// <summary>
        /// Rhino の地平面を読む。FormShot の床にはマテリアルを貼れないので、
        /// 「影のみ」でなければ地平面のマテリアルを付けた大きな板を items に加える。
        /// </summary>
        public static GroundSpec Ground(RhinoDoc doc, List<SceneItem> items)
        {
            var plane = doc.RenderSettings.GroundPlane;
            var metres = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Meters);

            // FormShot の座標は (x, z, -y)
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue;
            double minZ = double.MaxValue, maxZ = double.MinValue;
            foreach (var item in items)
                for (var i = 0; i < item.Positions.Length; i += 3)
                {
                    minX = Math.Min(minX, item.Positions[i]);
                    maxX = Math.Max(maxX, item.Positions[i]);
                    minY = Math.Min(minY, item.Positions[i + 1]);
                    minZ = Math.Min(minZ, item.Positions[i + 2]);
                    maxZ = Math.Max(maxZ, item.Positions[i + 2]);
                }
            if (items.Count == 0) { minX = maxX = minZ = maxZ = minY = 0; }

            var height = plane.AutoAltitude ? minY : plane.Altitude * metres;
            if (!plane.Enabled || plane.ShadowOnly) return new GroundSpec(plane.Enabled, height);

            // Rhino の地平面は無限なので、端が目立たない大きさにする
            var half = Math.Max(10, 100 * Math.Max(maxX - minX, maxZ - minZ));
            var cx = (minX + maxX) / 2;
            var cz = (minZ + maxZ) / 2;

            var render = RenderContent.FromId(doc, plane.MaterialInstanceId) as RenderMaterial;
            var id = render?.Id.ToString("N").Substring(0, 8) ?? "default";
            var spec = Describe(render, id);
            var textures = spec.Preset == null ? TextureExtractor.Extract(doc, null, render) : null;

            using var mesh = new Mesh();
            var positions = new List<float>();
            var normals = new List<float>();
            var uvs = textures == null ? null : new List<float>();
            var size = plane.TextureSize;
            var offset = plane.TextureOffset;
            var angle = -RhinoMath.ToRadians(plane.TextureRotation);
            foreach (var (sx, sz) in new[] { (-1, 1), (1, 1), (1, -1), (-1, -1) })
            {
                double x = cx + sx * half, z = cz + sz * half;
                // 物体の底面と重なってちらつかないように、わずかに下げる
                Push(positions, new[] { x, height - 1e-5, z });
                Push(normals, new[] { 0.0, 1, 0 });
                // テクスチャの 1 枚の大きさ・オフセット・回転はモデル座標で指定されている
                var u = x / metres - offset.X;
                var v = -z / metres - offset.Y;
                mesh.TextureCoordinates.Add(
                    (u * Math.Cos(angle) - v * Math.Sin(angle)) / Math.Max(1e-9, size.X),
                    (u * Math.Sin(angle) + v * Math.Cos(angle)) / Math.Max(1e-9, size.Y));
            }
            if (uvs != null)
                for (var i = 0; i < 4; i++) textures.AddUv(uvs, mesh, i);

            items.Add(new SceneItem("ground@" + id, "Rhino ground", positions.ToArray(), normals.ToArray(),
                new[] { 0, 1, 2, 0, 2, 3 }, spec with { Textures = textures?.Set }, uvs?.ToArray()));
            return new GroundSpec(false, height);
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
            var id = material?.Id.ToString("N").Substring(0, 8) ?? "default";
            var spec = Describe(material, id);
            var textures = spec.Preset == null ? TextureExtractor.Extract(doc, obj, material) : null;
            var uvs = textures == null ? null : new List<float>();
            spec = spec with { Textures = textures?.Set };
            foreach (var source in meshes)
            {
                if (source == null) continue;
                using var mesh = source.DuplicateMesh();
                // ボックスや平面のマッピングはオブジェクト座標で計算するので、変換の前に適用する
                textures?.ApplyMapping(obj, mesh);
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
                    textures?.AddUv(uvs, mesh, i);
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
            var name = string.IsNullOrEmpty(obj.Name) ? obj.ObjectType.ToString() : obj.Name;
            items.Add(new SceneItem(key + "@" + id, name, positions.ToArray(), normals.ToArray(),
                indices.ToArray(), spec, uvs?.ToArray()));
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

            // Rhino の「発光」マテリアル。色と強さで光り、表面の反射はない
            if (render.TypeId == ContentUuids.EmissionMaterialType)
            {
                var light = m.EmissionColor;
                var strength = Number(render, "intensity", 1);
                return new MaterialSpec(name, 0, 0, 0, 0, 1, 1,
                    Linear(light.R / 255f) * strength, Linear(light.G / 255f) * strength,
                    Linear(light.B / 255f) * strength, false, 1.5, EmissionStrength: strength);
            }

            var pbr = m.IsPhysicallyBased ? m.PhysicallyBased : null;
            if (pbr != null)
            {
                var c = pbr.BaseColor;
                var e = pbr.Emission;
                var glow = Number(render, "emission-multiplier", 1);
                // FormShot の不透明度 (geometry_opacity) は発光も薄くする。Rhino は薄くしないので補正する。
                // 0.5 未満はガラスになり、不透明度を送らないので補正しない
                if (pbr.Opacity >= 0.5) glow /= Math.Min(1, pbr.Opacity);
                return new MaterialSpec(name, Linear(c.R), Linear(c.G), Linear(c.B),
                    pbr.Metallic, pbr.Roughness, pbr.Opacity,
                    Linear(e.R) * glow, Linear(e.G) * glow, Linear(e.B) * glow,
                    pbr.Opacity < 0.5, pbr.OpacityIOR,
                    pbr.Clearcoat, pbr.ClearcoatRoughness, EmissionStrength: glow);
            }

            Color d = m.DiffuseColor;
            var glass = m.Transparency > 0.5;
            if (glass) d = m.TransparentColor;
            var roughness = 1.0 - Math.Clamp(m.Shine / Material.MaxShine, 0.0, 1.0);
            return new MaterialSpec(name, Linear(d.R / 255f), Linear(d.G / 255f), Linear(d.B / 255f),
                0, Math.Max(0.05, roughness), 1.0 - m.Transparency, 0, 0, 0, glass, m.IndexOfRefraction);
        }

        private static double Number(RenderMaterial render, string name, double fallback) =>
            render.GetParameter(name) is IConvertible value ? value.ToDouble(null) : fallback;

        private static double Linear(float srgb) =>
            srgb <= 0.04045f ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
    }
}
