using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace SakiViewShot.Core
{
    /// <summary>ライト 1 つ。位置はメートル、向きと位置は FormShot の座標 (Y アップ)。色は sRGB。</summary>
    public sealed record LightSpec(
        string Name, string Kind, double[] Position, double[] Direction, double[] XAxis,
        double R, double G, double B, double Power, double Width, double Height, double ConeAngle);

    /// <summary>
    /// Rhino の背景・環境・地面・ライトを FormShot の指定にしたもの。
    /// 既定値は FormShot の標準スタジオ(ライトなし)。
    /// </summary>
    public sealed record EnvironmentSpec
    {
        private const string LightGroup = "Rhino lights";

        public static readonly EnvironmentSpec Studio = new EnvironmentSpec();

        /// <summary>環境の画像 (equirectangular の .hdr か .exr)。null なら標準スタジオ。</summary>
        public string EnvironmentImage { get; init; }
        /// <summary>環境の回転(ラジアン)。</summary>
        public double Rotation { get; init; }
        public double Brightness { get; init; } = 1.0;

        /// <summary>背景の単色 (sRGB)。null なら環境を映す。</summary>
        public double[] BackgroundColour { get; init; }
        public bool Transparent { get; init; }
        public string Backplate { get; init; }
        /// <summary>画面の縦横比に引き伸ばす(グラデーション用)。false なら縦横比を保って切り抜く。</summary>
        public bool StretchBackplate { get; init; }

        public bool ShadowCatcher { get; init; } = true;
        /// <summary>地面の高さ(メートル)。null なら AutoFloor に任せる。</summary>
        public double? GroundHeight { get; init; }

        public IReadOnlyList<LightSpec> Lights { get; init; } = System.Array.Empty<LightSpec>();

        public void Apply(FormShotClient client)
        {
            var source = new JsonObject();
            if (EnvironmentImage != null) { source["kind"] = "hdri"; source["path"] = EnvironmentImage; }
            else source["kind"] = "studio";

            var values = new JsonObject
            {
                ["source"] = source,
                ["rotation"] = Rotation,
                ["brightness"] = Brightness,
                ["background"] = Transparent ? "transparent" : BackgroundColour != null ? "colour" : "environment",
                ["background_colour"] = BackgroundColour != null
                    ? Array(AcesCg(BackgroundColour)) : new JsonArray(0.9, 0.9, 0.9),
                ["backplate"] = null,
                ["background_image"] = null,
            };
            client.Command("environment.set", new JsonObject { ["values"] = values });
            if (Backplate != null)
                client.Command("environment.load_image", new JsonObject
                {
                    ["role"] = "backplate",
                    ["path"] = Backplate,
                    ["values"] = new JsonObject { ["fit"] = StretchBackplate ? "stretch" : "fill" },
                });

            var ground = new JsonObject { ["shadow_catcher"] = ShadowCatcher };
            if (GroundHeight is { } height) ground["height"] = height;
            client.Command("ground.set", new JsonObject { ["values"] = ground });

            ApplyLights(client);
        }

        private void ApplyLights(FormShotClient client)
        {
            // 前に送ったライトは、まとめて作り直す
            var summary = client.Command("scene.summary");
            var old = (summary["nodes"] as JsonArray)
                .Where(n => (string)n["name"] == LightGroup && (string)n["kind"] == "group")
                .Select(n => (JsonNode)int.Parse((string)n["id"]))
                .ToArray();
            if (old.Length > 0) client.Command("scene.remove", new JsonObject { ["ids"] = new JsonArray(old) });
            if (Lights.Count == 0) return;

            var group = client.Command("scene.add_group", new JsonObject { ["name"] = LightGroup });
            var parent = int.Parse((string)group["created"][0]);
            foreach (var light in Lights)
            {
                var shape = new JsonObject { ["kind"] = light.Kind };
                if (light.Kind == "sun") shape["angular_diameter"] = 0.0093;
                else if (light.Kind == "area_rect") { shape["width"] = light.Width; shape["height"] = light.Height; }
                else shape["radius"] = 0.0;
                if (light.Kind == "spot") { shape["cone_angle"] = light.ConeAngle; shape["blend"] = 0.3; }

                client.Command("scene.add_light", new JsonObject
                {
                    ["name"] = light.Name,
                    ["parent"] = parent,
                    ["light"] = new JsonObject
                    {
                        ["shape"] = shape,
                        ["power"] = light.Power,
                        ["unit"] = light.Kind == "sun" ? "lux" : "candela",
                        ["colour"] = new JsonObject
                        { ["mode"] = "rgb", ["rgb"] = Array(AcesCg(new[] { light.R, light.G, light.B })) },
                    },
                    ["transform"] = new JsonObject
                    {
                        ["translation"] = Array(light.Position),
                        ["rotation"] = Array(Orientation(light.Direction, light.XAxis)),
                    },
                });
            }
        }

        private static JsonArray Array(double[] v) => new JsonArray(v.Select(x => (JsonNode)x).ToArray());

        /// <summary>sRGB → FormShot の色 (ACEScg、リニア)。</summary>
        public static double[] AcesCg(double[] srgb)
        {
            static double Decode(double v) =>
                v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            double r = Decode(srgb[0]), g = Decode(srgb[1]), b = Decode(srgb[2]);
            return new[]
            {
                0.61309 * r + 0.33952 * g + 0.04737 * b,
                0.07019 * r + 0.91635 * g + 0.01345 * b,
                0.02061 * r + 0.10957 * g + 0.86981 * b,
            };
        }

        /// <summary>ローカル -Z を direction に、ローカル X をなるべく xAxis に向けるクォータニオン [x, y, z, w]。</summary>
        public static double[] Orientation(double[] direction, double[] xAxis)
        {
            var z = Unit(new[] { -direction[0], -direction[1], -direction[2] });
            var hint = xAxis ?? (Math.Abs(z[1]) < 0.99 ? new[] { 0.0, 1, 0 } : new[] { 1.0, 0, 0 });
            var x = xAxis != null ? xAxis : Cross(hint, z);
            var y = Unit(Cross(z, x));
            x = Cross(y, z);

            // 列が x, y, z の回転行列から変換する
            double m00 = x[0], m11 = y[1], m22 = z[2];
            var w = Math.Sqrt(Math.Max(0, 1 + m00 + m11 + m22)) / 2;
            var qx = Math.CopySign(Math.Sqrt(Math.Max(0, 1 + m00 - m11 - m22)) / 2, y[2] - z[1]);
            var qy = Math.CopySign(Math.Sqrt(Math.Max(0, 1 - m00 + m11 - m22)) / 2, z[0] - x[2]);
            var qz = Math.CopySign(Math.Sqrt(Math.Max(0, 1 - m00 - m11 + m22)) / 2, x[1] - y[0]);
            return new[] { qx, qy, qz, w };
        }

        private static double[] Unit(double[] v)
        {
            var n = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            return n < 1e-12 ? new[] { 0.0, 0, 1 } : new[] { v[0] / n, v[1] / n, v[2] / n };
        }

        private static double[] Cross(double[] a, double[] b) => new[]
        {
            a[1] * b[2] - a[2] * b[1],
            a[2] * b[0] - a[0] * b[2],
            a[0] * b[1] - a[1] * b[0],
        };
    }
}
