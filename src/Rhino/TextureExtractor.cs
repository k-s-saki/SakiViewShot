using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SakiViewShot.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Render;
using Slot = Rhino.Render.RenderMaterial.StandardChildSlots;

namespace SakiViewShot
{
    /// <summary>レンダーマテリアルのテクスチャを、FormShot に送る画像と UV にする。UI スレッドから呼ぶこと。</summary>
    internal sealed class TextureExtractor
    {
        private const int BakeSize = 1024;            // 手続き型テクスチャを画像にするときの大きさ
        private const double BumpMetres = 0.0015;      // 適用量 100% のバンプの高さ

        private static readonly HashSet<string> Warned = new();
        private static readonly Dictionary<(string, long), bool> NormalMaps = new();

        public TextureSet Set { get; private set; }
        private int _channel = 1;
        private Transform _local = Transform.Identity;   // テクスチャの繰り返し・オフセット・回転

        // 同じ入力に複数の欄が対応するときは、先に書いたものを使う
        private static readonly (Slot Slot, string Input, bool Colour)[] Pbr =
        {
            (Slot.PbrBaseColor, "base_color", true),
            (Slot.PbrMetallic, "base_metalness", false),
            (Slot.PbrRoughness, "specular_roughness", false),
            (Slot.PbrSpecular, "specular_weight", false),
            (Slot.PbrOpacity, "geometry_opacity", false),
            (Slot.PbrAlpha, "geometry_opacity", false),
            (Slot.PbrEmission, "emission_color", true),
            (Slot.PbrClearcoat, "coat_weight", false),
            (Slot.PbrClearcoatRoughness, "coat_roughness", false),
            (Slot.PbrSheen, "fuzz_weight", false),
            (Slot.PbrSubsurface, "subsurface_weight", false),
            (Slot.PbrSubSurfaceScattering, "subsurface_color", true),
            (Slot.Bump, "bump", false),
        };

        private static readonly (Slot Slot, string Input, bool Colour)[] Basic =
        {
            (Slot.Diffuse, "base_color", true),
            (Slot.Bump, "bump", false),
        };

        private static readonly Slot[] Unsupported =
        {
            Slot.PbrSpecularTint, Slot.PbrSheenTint, Slot.PbrAnisotropic,
            Slot.PbrAnisotropicRotation, Slot.PbrSubsurfaceScatteringRadius, Slot.PbrOpacityIor,
            Slot.PbrOpacityRoughness, Slot.PbrAmbientOcclusion, Slot.PbrDisplacement, Slot.PbrClearcoatBump,
        };

        /// <summary>使えるテクスチャが無ければ null。</summary>
        public static TextureExtractor Extract(RhinoDoc doc, RhinoObject obj, RenderMaterial render)
        {
            var material = render?.ToMaterial(RenderTexture.TextureGeneration.Skip);
            if (material == null) return null;

            foreach (var slot in Unsupported)
                if (Active(render, slot) != null)
                    Warn($"{render.Name}: {slot} のテクスチャは FormShot に送れません");

            // 通常マテリアルの透明度の欄は PBR の不透明度と同じ値
            if (!material.IsPhysicallyBased && Active(render, Slot.Transparency) != null)
                Warn($"{render.Name}: 透明度のテクスチャは FormShot に送れません");

            var result = new TextureExtractor();
            var list = new List<TextureSpec>();
            var first = true;
            foreach (var (slot, input, colour) in material.IsPhysicallyBased ? Pbr : Basic)
            {
                var texture = Active(render, slot);
                if (texture == null || list.Any(t => t.Input == input)) continue;
                try
                {
                    using var simulated = texture.SimulatedTexture(RenderTexture.TextureGeneration.Allow, BakeSize, obj);
                    var file = simulated?.Filename;
                    if (string.IsNullOrEmpty(file) || !File.Exists(file))
                    {
                        Warn($"{render.Name}: {slot} のテクスチャの画像が見つかりません");
                        continue;
                    }

                    var projection = texture.GetProjectionMode();
                    if (projection is not (TextureProjectionMode.MappingChannel or TextureProjectionMode.View))
                        Warn($"{render.Name}: 投影方法 {projection} は使えません。UV で貼ります");

                    var channel = texture.GetMappingChannel();
                    var local = texture.LocalMappingTransform;
                    if (first) { result._channel = channel; result._local = local; first = false; }
                    else if (channel != result._channel || !local.Equals(result._local))
                        Warn($"{render.Name}: テクスチャごとに違う配置は使えません。最初のテクスチャの配置を使います");

                    var name = input;
                    var amount = Amount(render, slot);
                    double? strength = null;
                    var isColour = colour;
                    if (slot == Slot.Bump)
                    {
                        // バンプの欄には法線マップと高さマップのどちらも入る
                        if (texture.IsNormalMap() || LooksLikeNormalMap(file)) { name = "normal"; strength = amount; }
                        else strength = amount * BumpMetres;
                        amount = 1;
                    }

                    file = Prepare(file, amount, Constant(material, input));
                    var hdr = file.EndsWith(".hdr", StringComparison.OrdinalIgnoreCase)
                        || file.EndsWith(".exr", StringComparison.OrdinalIgnoreCase);
                    list.Add(new TextureSpec(name, file, !isColour ? "data" : hdr ? "linear" : "srgb",
                        strength, File.GetLastWriteTimeUtc(file).Ticks));
                }
                catch (Exception e)
                {
                    Warn($"{render.Name}: {slot} のテクスチャを読めません: {e.Message}");
                }
            }
            if (list.Count == 0) return null;
            result.Set = new TextureSet(list);
            return result;
        }

        public void ApplyMapping(RhinoObject obj, Mesh mesh)
        {
            var mapping = obj.GetTextureMapping(_channel, out var transform);
            if (mapping != null) mesh.SetTextureCoordinates(mapping, transform, false);
        }

        public void AddUv(List<float> uvs, Mesh mesh, int vertex)
        {
            var p = Point3d.Origin;
            if (vertex < mesh.TextureCoordinates.Count)
            {
                var uv = mesh.TextureCoordinates[vertex];
                p = new Point3d(uv.X, uv.Y, 0);
            }
            p.Transform(_local);
            uvs.Add((float)p.X);
            uvs.Add((float)(1 - p.Y));   // FormShot の v は下向き
        }

        private static RenderTexture Active(RenderMaterial render, Slot slot) =>
            render.GetTextureOnFromUsage(slot) ? render.GetTextureFromUsage(slot) : null;

        private static double Amount(RenderMaterial render, Slot slot)
        {
            var amount = render.GetTextureAmountFromUsage(slot) / 100;   // Rhino はパーセントで返す
            return Math.Round(Math.Clamp(amount, 0, 1), 3);
        }

        /// <summary>適用量が 100% 未満のときに画像と混ぜる色。</summary>
        private static Color Constant(Material material, string input)
        {
            static Color Gray(double v)
            {
                var g = (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
                return Color.FromArgb(g, g, g);
            }
            var pbr = material.IsPhysicallyBased ? material.PhysicallyBased : null;
            if (pbr == null) return material.DiffuseColor;
            return input switch
            {
                "base_color" => pbr.BaseColor.AsSystemColor(),
                "emission_color" => pbr.Emission.AsSystemColor(),
                "subsurface_color" => pbr.BaseColor.AsSystemColor(),
                "base_metalness" => Gray(pbr.Metallic),
                "specular_roughness" => Gray(pbr.Roughness),
                "specular_weight" => Gray(pbr.Specular),
                "geometry_opacity" => Gray(pbr.Opacity),
                "coat_weight" => Gray(pbr.Clearcoat),
                "coat_roughness" => Gray(pbr.ClearcoatRoughness),
                "fuzz_weight" => Gray(pbr.Sheen),
                "subsurface_weight" => Gray(pbr.Subsurface),
                _ => Color.Black,
            };
        }

        /// <summary>FormShot が読める形式にして、適用量を画像に反映する。</summary>
        private static string Prepare(string file, double amount, Color constant)
        {
            var extension = Path.GetExtension(file).ToLowerInvariant();
            if (extension is ".hdr" or ".exr") return file;
            if (amount >= 1 && extension is ".png" or ".jpg" or ".jpeg") return file;

            var info = new FileInfo(file);
            var key = $"{file}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{amount}|{constant.ToArgb()}";
            var folder = Path.Combine(Path.GetTempPath(), "SakiViewShot", "textures");
            var path = Path.Combine(folder,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).Substring(0, 24) + ".png");
            if (File.Exists(path)) return path;

            Directory.CreateDirectory(folder);
            using var source = new Bitmap(file);
            using var target = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(target))
            using (var attributes = new ImageAttributes())
            {
                var a = (float)Math.Min(amount, 1);
                attributes.SetColorMatrix(new ColorMatrix(new[]
                {
                    new[] { a, 0f, 0f, 0f, 0f },
                    new[] { 0f, a, 0f, 0f, 0f },
                    new[] { 0f, 0f, a, 0f, 0f },
                    new[] { 0f, 0f, 0f, 1f, 0f },
                    new[] { (1 - a) * constant.R / 255f, (1 - a) * constant.G / 255f, (1 - a) * constant.B / 255f, 0f, 1f },
                }));
                graphics.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height),
                    0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
            target.Save(path, ImageFormat.Png);
            return path;
        }

        /// <summary>青が強く、赤と緑が中間に集まる画像は法線マップとみなす。</summary>
        private static bool LooksLikeNormalMap(string file)
        {
            var extension = Path.GetExtension(file).ToLowerInvariant();
            if (extension is ".hdr" or ".exr") return false;
            var key = (file, File.GetLastWriteTimeUtc(file).Ticks);
            if (NormalMaps.TryGetValue(key, out var known)) return known;
            using var image = new Bitmap(file);
            double r = 0, g = 0, b = 0;
            const int n = 32;
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var c = image.GetPixel(x * image.Width / n, y * image.Height / n);
                    r += c.R; g += c.G; b += c.B;
                }
            r /= n * n; g /= n * n; b /= n * n;
            return NormalMaps[key] = b > 190 && Math.Abs(r - 128) < 40 && Math.Abs(g - 128) < 40;
        }

        private static void Warn(string message)
        {
            if (Warned.Add(message)) RhinoApp.WriteLine("SakiViewShot: " + message);
        }
    }
}
