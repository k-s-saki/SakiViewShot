using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace SakiViewShot.Core
{
    /// <summary>
    /// FormShot のマテリアルプリセット。色などは Rhino 上の見た目用の近似で、
    /// レンダリングには FormShot 側のプリセット (Id) を使う。色は sRGB。
    /// </summary>
    public sealed record MaterialPreset(
        string Id, string Name, string Category, double R, double G, double B,
        double Metallic, double Roughness, double Opacity, double Ior, double Coat, double CoatRoughness);

    public static class PresetLibrary
    {
        /// <summary>Rhino のマテリアルのメモ欄に、この後ろにプリセット ID を書く。</summary>
        private const string Marker = "formshot:";

        public static string NoteFor(string id) => Marker + id;

        public static string IdFromNote(string note)
        {
            if (note == null || !note.StartsWith(Marker, StringComparison.Ordinal)) return null;
            var id = note.Substring(Marker.Length).Split('\n')[0].Trim();
            return id.Length == 0 ? null : id;
        }

        /// <summary>formshot-engine-backend.exe の隣にある library\materials。</summary>
        public static string FolderFor(string backendPath) => string.IsNullOrEmpty(backendPath)
            ? null : Path.Combine(Path.GetDirectoryName(backendPath), "library", "materials");

        public static IEnumerable<MaterialPreset> Load(string folder)
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                var json = JsonNode.Parse(File.ReadAllText(file));
                if ((string)json["format"] == "formshot-material-preset") yield return Parse(json);
            }
        }

        /// <summary>
        /// プリセットを「分類\名前.rmtl」として root の下に書き出し、書いた数を返す。
        /// Rhino の保存機能は 1 個ごとにサムネイルを描いて遅いので、ファイルを直接書く。
        /// </summary>
        public static int Export(string folder, string root)
        {
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var preset in Load(folder))
            {
                var directory = Path.Combine(root, FileName(preset.Category));
                Directory.CreateDirectory(directory);
                // Rhino はファイル名をマテリアル名にする
                var path = Path.Combine(directory, FileName(preset.Name) + ".rmtl");
                if (!written.Add(path))
                {
                    path = Path.Combine(directory, FileName(preset.Name + " (" + preset.Id.Replace('/', ' ') + ")") + ".rmtl");
                    written.Add(path);
                }
                File.WriteAllText(path, Rmtl(preset).ToString(), Encoding.UTF8);
            }
            return written.Count;
        }

        /// <summary>Rhino の物理ベースマテリアルのファイル。書いていない値は Rhino の既定値になる。</summary>
        private static XElement Rmtl(MaterialPreset p)
        {
            const string PhysicallyBased = "5A8D7B9B-CDC9-49DE-8C16-2EF64FB097AB";

            static XElement Parameter(string name, string type, string value) =>
                new XElement("parameter", new XAttribute("name", name), new XAttribute("type", type), value);
            static string Text(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            static XElement Number(string name, double v) => Parameter(name, "double", Text(v));

            return new XElement("xml",
                new XElement("material",
                    new XAttribute("type-name", PhysicallyBased.ToLowerInvariant()),
                    new XAttribute("type-id", PhysicallyBased),
                    new XAttribute("notes", NoteFor(p.Id)),
                    new XElement("parameters-v8",
                        Parameter("pbr-base-color", "color", $"{Text(p.R)},{Text(p.G)},{Text(p.B)},1"),
                        Number("pbr-metallic", p.Metallic),
                        Number("pbr-roughness", p.Roughness),
                        Number("pbr-opacity", p.Opacity),
                        Number("pbr-opacity-ior", p.Ior),
                        Number("pbr-clearcoat", p.Coat),
                        Number("pbr-clearcoat-roughness", p.CoatRoughness))));
        }

        private static string FileName(string name) =>
            string.Join("_", name.Split(Path.GetInvalidFileNameChars()));

        private static MaterialPreset Parse(JsonNode json)
        {
            var p = json["params"];
            var type = (string)json["type"] ?? "";
            double Number(string key, double fallback) => p?[key] is { } v ? (double)v : fallback;

            var clear = type.StartsWith("glass", StringComparison.Ordinal) || type is "gem" or "liquid" or "plastic_clear";
            var color = (clear ? p?["transmission_color"] : null)
                ?? (type == "emissive" ? p?["emission_color"] : null)
                ?? p?["base_color"];
            var (r, g, b) = color is JsonArray c ? Srgb((double)c[0], (double)c[1], (double)c[2]) : (0.8, 0.8, 0.8);
            var metal = type.StartsWith("metal", StringComparison.Ordinal) ? 1.0 : 0.0;

            return new MaterialPreset((string)json["id"], (string)json["name"], (string)json["category"] ?? "Other",
                r, g, b, Number("base_metalness", metal), Number("specular_roughness", 0.3),
                clear ? 0.3 : 1.0, Number("specular_ior", 1.5),
                Number("coat_weight", 0), Number("coat_roughness", 0));
        }

        /// <summary>FormShot の色 (ACEScg、リニア) → sRGB。</summary>
        private static (double, double, double) Srgb(double r, double g, double b)
        {
            static double Encode(double v)
            {
                v = Math.Clamp(v, 0, 1);
                return v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
            }
            return (Encode(1.70505 * r - 0.62179 * g - 0.08326 * b),
                    Encode(-0.13026 * r + 1.14080 * g - 0.01055 * b),
                    Encode(-0.02400 * r - 0.12897 * g + 1.15297 * b));
        }
    }
}
