using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using SakiViewShot.Core;
using Rhino;
using Rhino.Display;
using Rhino.Geometry;
using Rhino.Render;

namespace SakiViewShot
{
    /// <summary>Rhino の背景・環境・太陽・ライトを読み取る。UI スレッドから呼ぶこと。</summary>
    internal static class EnvironmentExtractor
    {
        /// <summary>Rhino の強さ 1 に相当する、モデル位置での照度(FormShot の単位)。</summary>
        private const double LightScale = 120;
        private const double SunScale = 220;
        private const double DimmedStudio = 0.2;

        public static EnvironmentSpec Extract(RhinoDoc doc, RhinoViewport viewport, List<string> report)
        {
            var settings = doc.RenderSettings;
            var metres = RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Meters);
            var spec = EnvironmentSpec.Studio;

            var background = settings.BackgroundStyle;
            var environment = settings.Skylight.Enabled
                ? Environment(settings, RenderSettings.EnvironmentUsage.Skylighting) : null;
            if (background == BackgroundStyle.Environment)
                environment ??= Environment(settings, RenderSettings.EnvironmentUsage.Background);
            var lighting = environment?.SimulateEnvironment(true);
            // 環境の回転は、画像の横方向のオフセット(1 で一周)になる
            var texture = environment?.FindChild(environment.TextureChildSlotName) as RenderTexture;
            var offset = texture?.GetOffset().X ?? 0;

            // HDR のテクスチャはシミュレーション結果が内部キャッシュになり読めないので、元のファイルを優先する
            var file = texture?.Filename;
            // 別の PC で保存したファイルは画像の場所が違うので、Rhino の検索に任せる
            if (!string.IsNullOrEmpty(file) && !File.Exists(file))
            {
                var found = Rhino.Render.Utilities.FindFile(doc, file);
                if (!string.IsNullOrEmpty(found) && File.Exists(found)) file = found;
                else report.Add($"注意: 環境画像が見つかりません: {file}");
            }
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) file = lighting?.BackgroundImage?.Filename;
            if (!string.IsNullOrEmpty(file) && File.Exists(file))
            {
                // Rhino は環境画像を左右反転して映すので、反転して 90 度回すと向きが合う
                var mirrored = ToHdr(file);
                spec = spec with
                {
                    EnvironmentImage = mirrored ?? file,
                    Rotation = mirrored != null ? Math.PI / 2 + 2 * Math.PI * offset : 0,
                };
                report.Add($"環境: 画像 {Path.GetFileName(file)}");
                if (mirrored == null)
                    report.Add("注意: この形式は変換できないため、向きが Rhino と合いません");
                if (lighting.BackgroundProjection != SimulatedEnvironment.BackgroundProjections.Emap)
                    report.Add("注意: 全天球 (equirectangular) 以外の投影は、向きや形がずれます");
            }
            // 画像のない環境は、単色で照らすと陰影がなくなるので標準スタジオにする
            else report.Add("環境: FormShot の標準スタジオ");

            switch (background)
            {
                case BackgroundStyle.SolidColor:
                    spec = spec with { BackgroundColour = Rgb(settings.BackgroundColorTop) };
                    report.Add("背景: 単色");
                    break;
                case BackgroundStyle.Gradient:
                    spec = spec with
                    {
                        Backplate = Gradient(settings.BackgroundColorTop, settings.BackgroundColorBottom),
                        StretchBackplate = true,
                    };
                    report.Add("背景: グラデーション");
                    break;
                case BackgroundStyle.WallpaperImage:
                    var wallpaper = viewport?.WallpaperFilename;
                    if (!string.IsNullOrEmpty(wallpaper) && File.Exists(wallpaper))
                    {
                        spec = spec with { Backplate = wallpaper };
                        report.Add("背景: 壁紙 " + Path.GetFileName(wallpaper));
                    }
                    else report.Add("背景: このビューに壁紙がないので、環境を映します");
                    break;
                default:
                    report.Add("背景: 環境");
                    break;
            }
            if (settings.TransparentBackground)
            {
                spec = spec with { Transparent = true };
                report.Add("背景: 透明");
            }

            var lights = Lights(doc, metres, report);
            // スカイライトがオフでライトがあるときは、スタジオの光で埋もれないように暗くする
            if (spec.EnvironmentImage == null && !settings.Skylight.Enabled && lights.Count > 0)
                spec = spec with { Brightness = DimmedStudio };
            return spec with { Lights = lights };
        }

        private static RenderEnvironment Environment(RenderSettings settings, RenderSettings.EnvironmentUsage usage) =>
            settings.RenderEnvironment(usage, RenderSettings.EnvironmentPurpose.ForRendering);

        /// <summary>FormShot は PNG や JPEG の環境画像を照明に使わないので、Radiance HDR に変換する。</summary>
        private static string ToHdr(string file)
        {
            var extension = Path.GetExtension(file).ToLowerInvariant();
            // .exr は読めないので、そのまま渡す
            if (extension == ".exr") return null;

            var folder = Path.Combine(Path.GetTempPath(), "SakiViewShot");
            Directory.CreateDirectory(folder);
            var stamp = File.GetLastWriteTimeUtc(file).Ticks;
            var path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file)}-{stamp:X}-m.hdr");

            if (extension == ".hdr") return RadianceImage.Mirror(file, path) ? path : null;

            using var source = new Bitmap(file);
            var width = Math.Min(source.Width, 4096);
            var height = Math.Max(1, source.Height * width / source.Width);
            using var bitmap = new Bitmap(source, width, height);
            bitmap.RotateFlip(RotateFlipType.RotateNoneFlipX);
            var linear = new double[256];
            for (var i = 0; i < 256; i++)
            {
                var v = i / 255.0;
                linear[i] = v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }

            var data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            using (var output = File.Create(path))
            {
                var header = System.Text.Encoding.ASCII.GetBytes(
                    $"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {height} +X {width}\n");
                output.Write(header, 0, header.Length);
                var row = new byte[width * 4];
                var rgbe = new byte[width * 4];
                for (var y = 0; y < height; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    for (var x = 0; x < width * 4; x += 4)
                    {
                        double r = linear[row[x + 2]], g = linear[row[x + 1]], b = linear[row[x]];
                        var max = Math.Max(r, Math.Max(g, b));
                        var exponent = max < 1e-32 ? -128 : Math.ILogB(max) + 1;
                        var scale = max < 1e-32 ? 0 : Math.ScaleB(256, -exponent);
                        rgbe[x] = (byte)(r * scale);
                        rgbe[x + 1] = (byte)(g * scale);
                        rgbe[x + 2] = (byte)(b * scale);
                        rgbe[x + 3] = (byte)(exponent + 128);
                    }
                    output.Write(rgbe, 0, rgbe.Length);
                }
            }
            bitmap.UnlockBits(data);
            return path;
        }

        private static List<LightSpec> Lights(RhinoDoc doc, double metres, List<string> report)
        {
            var lights = new List<LightSpec>();
            var box = BoundingBox.Empty;
            foreach (var obj in doc.Objects)
                if (obj.Visible && obj.Geometry is not Light) box.Union(obj.Geometry.GetBoundingBox(false));
            var centre = box.IsValid ? box.Center : Point3d.Origin;

            var sun = doc.RenderSettings.Sun;
            if (sun.Enabled)
            {
                var light = sun.Light;
                lights.Add(Make("Rhino sun", "sun", Point3d.Origin, light.Direction, metres,
                    light.Diffuse, SunScale * sun.Intensity));
                report.Add("太陽: あり");
            }

            var skipped = 0;
            foreach (var obj in doc.Lights)
            {
                if (obj.IsDeleted) continue;
                var light = obj.LightGeometry;
                if (light == null || !light.IsEnabled || light.IsSunLight) continue;
                var name = string.IsNullOrEmpty(obj.Name) ? "Rhino light" : obj.Name;

                // Rhino のライトは距離で減衰しないので、モデルの中心で同じ明るさになる強さにする
                var distance = Math.Max(0.01, light.Location.DistanceTo(centre) * metres);
                var candela = LightScale * light.Intensity * distance * distance;

                if (light.IsPointLight)
                    lights.Add(Make(name, "point", light.Location, -Vector3d.ZAxis, metres, light.Diffuse, candela));
                else if (light.IsSpotLight)
                    lights.Add(Make(name, "spot", light.Location, light.Direction, metres, light.Diffuse, candela)
                        with { ConeAngle = 2 * light.SpotAngleRadians });
                else if (light.IsDirectionalLight)
                    lights.Add(Make(name, "sun", light.Location, light.Direction, metres,
                        light.Diffuse, SunScale * light.Intensity));
                else if (light.IsRectangularLight)
                {
                    var length = light.Length;
                    var width = light.Width;
                    var middle = light.Location + (length + width) * 0.5;
                    lights.Add(Make(name, "area_rect", middle, light.Direction, metres, light.Diffuse, candela) with
                    {
                        XAxis = CameraMath.ToYUp(length.X, length.Y, length.Z, 1 / Math.Max(1e-9, length.Length)),
                        Width = length.Length * metres,
                        Height = width.Length * metres,
                    });
                }
                else skipped++;
            }
            report.Add($"ライト: {lights.Count - (sun.Enabled ? 1 : 0)} 個");
            if (skipped > 0) report.Add($"注意: 対応していない種類のライト {skipped} 個は送りません");
            return lights;
        }

        private static LightSpec Make(string name, string kind, Point3d position, Vector3d direction, double metres,
            Color colour, double power)
        {
            var d = direction;
            d.Unitize();
            var c = Rgb(colour);
            return new LightSpec(name, kind,
                CameraMath.ToYUp(position.X, position.Y, position.Z, metres),
                CameraMath.ToYUp(d.X, d.Y, d.Z, 1.0),
                null, c[0], c[1], c[2], power, 0, 0, 0);
        }

        private static double[] Rgb(Color c) => new[] { c.R / 255.0, c.G / 255.0, c.B / 255.0 };
        private static double[] Rgb(Color4f c) => new double[] { c.R, c.G, c.B };

        /// <summary>グラデーション背景は、同じ見た目の画像を作って backplate にする。</summary>
        private static string Gradient(Color top, Color bottom)
        {
            var folder = Path.Combine(Path.GetTempPath(), "SakiViewShot");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"gradient-{top.ToArgb():X8}-{bottom.ToArgb():X8}.png");
            using var bitmap = new Bitmap(16, 512);
            using (var g = Graphics.FromImage(bitmap))
            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, 16, 512), top, bottom, 90f))
                g.FillRectangle(brush, 0, 0, 16, 512);
            bitmap.Save(path, ImageFormat.Png);
            return path;
        }
    }
}
