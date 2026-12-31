using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SakiViewShot.Core
{
    /// <summary>前回送った内容と比較して、変わった分だけの link.sync を組み立てる。</summary>
    public sealed class SyncPlanner
    {
        private const int ChunkBytes = 24 << 20;   // 1 行の上限は 64 MiB
        private const int MaxMeshBytes = 56 << 20;

        private Dictionary<string, (string Mesh, MaterialSpec Material)> _sent = new();
        private long _txn;

        public bool HasSent => _sent.Count > 0;
        public void Reset() => _sent = new();

        public long NextTxn() => _txn = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), _txn + 1);

        public sealed class Plan
        {
            public List<JsonObject> Requests { get; } = new();
            public List<string> Warnings { get; } = new();
            internal Dictionary<string, (string, MaterialSpec)> Next { get; } = new();
        }

        public void Commit(Plan plan) =>
            _sent = plan.Next.ToDictionary(p => p.Key, p => ((string)p.Value.Item1, p.Value.Item2));

        public Plan Build(string source, IReadOnlyList<SceneItem> items, bool clientMaterials)
        {
            var plan = new Plan();
            var upserts = new JsonArray();
            var size = 0;
            var changed = false;

            void Flush()
            {
                if (upserts.Count == 0) return;
                plan.Requests.Add(Request(source, upserts, false, clientMaterials));
                upserts = new JsonArray();
                size = 0;
            }

            foreach (var item in items)
            {
                var positions = Pack(item.Positions);
                var normals = item.Normals == null ? null : Pack(item.Normals);
                var indices = Pack(item.Indices);
                var uvs = item.Uvs == null ? null : Pack(item.Uvs);
                var bytes = positions.Length + (normals?.Length ?? 0) + indices.Length + (uvs?.Length ?? 0);
                if (bytes > MaxMeshBytes)
                {
                    plan.Warnings.Add($"{item.Name}: メッシュが大きすぎるため送信しません(レンダーメッシュを粗くしてください)");
                    continue;
                }
                var digest = Convert.ToBase64String(SHA256.HashData(
                    System.Text.Encoding.ASCII.GetBytes(positions + "|" + normals + "|" + indices + "|" + uvs)));
                plan.Next[item.Key] = (digest, item.Material);

                var known = _sent.TryGetValue(item.Key, out var before);
                var newMesh = !known || before.Mesh != digest;
                var newMaterial = !known || !Equals(before.Material, item.Material);
                if (!newMesh && !newMaterial) continue;
                changed = true;

                var upsert = new JsonObject { ["key"] = item.Key, ["name"] = item.Name };
                if (newMesh)
                {
                    var mesh = new JsonObject { ["positions"] = positions, ["indices"] = indices };
                    if (normals != null) mesh["normals"] = normals;
                    if (uvs != null) mesh["uvs"] = uvs;
                    upsert["mesh"] = mesh;
                    if (size + bytes > ChunkBytes) Flush();
                    size += bytes;
                }
                if (newMaterial) upsert["material"] = Material(item.Material, clientMaterials);
                upserts.Add((JsonNode)upsert);
            }
            Flush();

            if (_sent.Keys.Any(k => !plan.Next.ContainsKey(k))) changed = true;
            if (changed || !HasSent)
            {
                // complete: true で、今回のシーンに無いパーツ(削除・非表示)を FormShot 側で隠す
                var all = new JsonArray();
                foreach (var key in plan.Next.Keys) all.Add((JsonNode)new JsonObject { ["key"] = key });
                plan.Requests.Add(Request(source, all, true, clientMaterials));
                foreach (var request in plan.Requests) request["txn"] = NextTxn();
            }
            return plan;
        }

        private static JsonObject Request(string source, JsonArray upserts, bool complete, bool clientMaterials)
        {
            var request = new JsonObject
            {
                ["source"] = source,
                ["label"] = "Rhino sync",
                ["complete"] = complete,
                ["upserts"] = upserts,
            };
            if (clientMaterials) request["material_policy"] = "client";
            return request;
        }

        private static JsonObject Material(MaterialSpec m, bool protocol2)
        {
            static double Unit(double v) => double.IsNaN(v) ? 0 : Math.Round(Math.Clamp(v, 0, 1), 6);
            // FormShot のプリセットはグラフ(フレークなど)ごと適用される。他の項目は送らない
            if (m.Preset != null && protocol2)
                return new JsonObject { ["name"] = m.Name, ["preset"] = m.Preset };
            var json = new JsonObject
            {
                ["name"] = m.Name,
                ["base_color"] = new JsonArray(Unit(m.R), Unit(m.G), Unit(m.B)),
                ["metallic"] = Unit(m.Metallic),
                ["roughness"] = Unit(m.Roughness),
                ["opacity"] = Unit(m.Opacity),
                ["emission"] = new JsonArray(Math.Max(0, m.EmissionR), Math.Max(0, m.EmissionG), Math.Max(0, m.EmissionB)),
            };
            if (!protocol2) return json;
            var surface = new JsonObject();
            if (m.Glass)
            {
                json["type"] = "glass";
                json["opacity"] = 1.0;
                surface["specular_ior"] = Math.Clamp(m.Ior, 1.0, 3.0);
            }
            if (m.Coat > 0)
            {
                // クリアコート(自動車の塗装など)
                surface["coat_weight"] = Unit(m.Coat);
                surface["coat_roughness"] = Unit(m.CoatRoughness);
            }
            if (surface.Count > 0) json["surface"] = surface;
            if (m.Textures != null)
            {
                var textures = new JsonObject();
                foreach (var t in m.Textures.Items)
                {
                    var entry = new JsonObject { ["path"] = t.Path, ["colour_space"] = t.ColourSpace };
                    if (t.Strength is double strength) entry["strength"] = strength;
                    textures[t.Input] = entry;
                    // テクスチャは定数を置き換える。発光は倍率を定数にして掛ける
                    if (t.Input == "emission_color")
                    {
                        var k = Math.Max(0, m.EmissionStrength);
                        json["emission"] = new JsonArray(k, k, k);
                        entry["multiply"] = true;
                    }
                }
                json["textures"] = textures;
            }
            return json;
        }

        private static string Pack(float[] values) => Encode(values, values.Length * sizeof(float));
        private static string Pack(int[] values) => Encode(values, values.Length * sizeof(int));

        private static string Encode(Array values, int length)
        {
            var bytes = new byte[length];
            Buffer.BlockCopy(values, 0, bytes, 0, length);   // Windows / macOS はリトルエンディアン
            return Convert.ToBase64String(bytes);
        }
    }
}
