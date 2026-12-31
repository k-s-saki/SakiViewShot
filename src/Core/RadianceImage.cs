using System;
using System.IO;
using System.Text;

namespace SakiViewShot.Core
{
    /// <summary>Radiance HDR (.hdr) の左右反転。</summary>
    public static class RadianceImage
    {
        /// <summary>反転した画像を target に書く。対応していない形式なら false。</summary>
        public static bool Mirror(string source, string target)
        {
            using var input = new BufferedStream(File.OpenRead(source));
            var line = ReadLine(input);
            if (line == null || !line.StartsWith("#?", StringComparison.Ordinal)) return false;
            var header = new StringBuilder(line + "\n");
            while ((line = ReadLine(input)) != null && line.Length > 0) header.Append(line).Append('\n');

            var resolution = ReadLine(input);
            var parts = resolution?.Split(' ');
            if (parts == null || parts.Length != 4 || parts[0] != "-Y" || parts[2] != "+X"
                || !int.TryParse(parts[1], out var height) || !int.TryParse(parts[3], out var width)
                || width <= 0 || width > 32768 || height <= 0 || height > 32768)
                return false;

            using var output = new BufferedStream(File.Create(target));
            var head = Encoding.ASCII.GetBytes(header + "\n" + resolution + "\n");
            output.Write(head, 0, head.Length);

            var row = new byte[width * 4];
            var flipped = new byte[width * 4];
            for (var y = 0; y < height; y++)
            {
                if (!ReadRow(input, row, width)) return false;
                for (var x = 0; x < width; x++)
                    Array.Copy(row, x * 4, flipped, (width - 1 - x) * 4, 4);
                // 圧縮せずに書く
                output.Write(flipped, 0, flipped.Length);
            }
            return true;
        }

        private static bool ReadRow(Stream input, byte[] row, int width)
        {
            if (!Fill(input, row, 0, 4)) return false;
            var runLength = width >= 8 && width < 32768
                && row[0] == 2 && row[1] == 2 && ((row[2] << 8) | row[3]) == width;
            // 無圧縮。古い形式の圧縮には対応しない
            if (!runLength)
                return !(row[0] == 1 && row[1] == 1 && row[2] == 1) && Fill(input, row, 4, row.Length - 4);

            // 成分(R, G, B, E)ごとに圧縮されている
            for (var channel = 0; channel < 4; channel++)
            {
                for (var x = 0; x < width;)
                {
                    var count = input.ReadByte();
                    var run = count > 128;
                    if (run) count -= 128;
                    if (count <= 0 || x + count > width) return false;
                    var value = run ? input.ReadByte() : 0;
                    for (var i = 0; i < count; i++, x++)
                    {
                        if (!run) value = input.ReadByte();
                        if (value < 0) return false;
                        row[x * 4 + channel] = (byte)value;
                    }
                }
            }
            return true;
        }

        private static bool Fill(Stream input, byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                var read = input.Read(buffer, offset, count);
                if (read <= 0) return false;
                offset += read;
                count -= read;
            }
            return true;
        }

        private static string ReadLine(Stream input)
        {
            var text = new StringBuilder();
            int c;
            while ((c = input.ReadByte()) >= 0 && c != '\n' && text.Length < 4096) text.Append((char)c);
            return c < 0 && text.Length == 0 ? null : text.ToString().TrimEnd('\r');
        }
    }
}
