using System;

namespace FormShotRhino.Core
{
    public static class CameraMath
    {
        /// <summary>Rhino (Z アップ) → FormShot (Y アップ): (x, y, z) → (x, z, -y)。</summary>
        public static double[] ToYUp(double x, double y, double z, double scale) =>
            new[] { x * scale, z * scale, -y * scale };

        /// <param name="location">Rhino のカメラ位置(モデル単位)</param>
        /// <param name="direction">視線方向(正規化不要)</param>
        /// <param name="metres">モデル単位 → メートル</param>
        public static CameraState FromFrustum(
            double[] location, double[] direction, double[] up, double targetDistance,
            double left, double right, double bottom, double top, double near,
            bool parallel, double metres)
        {
            var len = Math.Sqrt(direction[0] * direction[0] + direction[1] * direction[1] + direction[2] * direction[2]);
            var reach = targetDistance > 1e-9 ? targetDistance : 1.0;
            var position = ToYUp(location[0], location[1], location[2], metres);
            var d = ToYUp(direction[0] / len, direction[1] / len, direction[2] / len, 1.0);
            var target = new[]
            {
                position[0] + d[0] * reach * metres,
                position[1] + d[1] * reach * metres,
                position[2] + d[2] * reach * metres,
            };
            var width = right - left;
            var height = top - bottom;
            var focal = parallel ? 50.0 : CameraState.SensorWidthMm * near / width;
            var shiftX = parallel ? 0.0 : (right + left) * 0.5 / width;
            var shiftY = parallel ? 0.0 : (top + bottom) * 0.5 / height;
            return new CameraState(position, target, ToYUp(up[0], up[1], up[2], 1.0),
                focal, parallel, height * metres, shiftX, shiftY);
        }
    }
}
