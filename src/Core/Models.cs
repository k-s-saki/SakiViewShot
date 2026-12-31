using System;
using System.Collections.Generic;
using System.Linq;

namespace SakiViewShot.Core
{
    /// <summary>色はすべてリニア RGB。</summary>
    public sealed record MaterialSpec(
        string Name, double R, double G, double B,
        double Metallic, double Roughness, double Opacity,
        double EmissionR, double EmissionG, double EmissionB,
        bool Glass, double Ior,
        double Coat = 0, double CoatRoughness = 0,
        string Preset = null, TextureSet Textures = null,
        double EmissionStrength = 1);   // 発光のテクスチャに掛ける倍率

    /// <summary>FormShot の入力 1 つに貼る画像。Stamp はファイルの更新時刻(差し替えの検知用)。</summary>
    public sealed record TextureSpec(string Input, string Path, string ColourSpace, double? Strength = null, long Stamp = 0);

    /// <summary>中身で比較できるテクスチャの一覧。</summary>
    public sealed class TextureSet : IEquatable<TextureSet>
    {
        public IReadOnlyList<TextureSpec> Items { get; }
        public TextureSet(IReadOnlyList<TextureSpec> items) => Items = items;
        public bool Equals(TextureSet other) => other != null && Items.SequenceEqual(other.Items);
        public override bool Equals(object obj) => Equals(obj as TextureSet);
        public override int GetHashCode() => Items.Aggregate(0, (h, t) => HashCode.Combine(h, t));
    }

    /// <summary>頂点はワールド座標、FormShot の座標系(メートル、Y アップ)。</summary>
    public sealed record SceneItem(
        string Key, string Name, float[] Positions, float[] Normals, int[] Indices, MaterialSpec Material,
        float[] Uvs = null);   // 頂点ごとの (u, v)。v は下向き

    /// <summary>地面。Height はメートル。ShadowCatcher が false なら影を受ける床を消す。</summary>
    public sealed record GroundSpec(bool ShadowCatcher, double Height);

    public sealed record CameraState(
        double[] Position, double[] Target, double[] Up,
        double FocalLengthMm, bool Orthographic, double OrthoHeight, double ShiftX, double ShiftY)
    {
        public const double SensorWidthMm = 36.0;

        public bool NearlyEquals(CameraState o) =>
            o != null && Orthographic == o.Orthographic
            && Close(Position, o.Position) && Close(Target, o.Target) && Close(Up, o.Up)
            && Close(FocalLengthMm, o.FocalLengthMm) && Close(OrthoHeight, o.OrthoHeight)
            && Close(ShiftX, o.ShiftX) && Close(ShiftY, o.ShiftY);

        private static bool Close(double a, double b) => Math.Abs(a - b) <= 1e-5 * Math.Max(1.0, Math.Abs(a));
        private static bool Close(double[] a, double[] b) => Close(a[0], b[0]) && Close(a[1], b[1]) && Close(a[2], b[2]);
    }

    public sealed record Frame(byte[] Png, int Samples, bool Completed, CameraState Camera);
}
