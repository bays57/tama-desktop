using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace NagiDesk
{
    // Keep compressed frames in memory. The capture bitmap belongs to the caller.
    internal sealed class GameFrame
    {
        const int LongEdge = 1280, MaxBytes = 2 * 1024 * 1024;
        static readonly ImageCodecInfo JpegCodec = Array.Find(ImageCodecInfo.GetImageEncoders(),
            codec => codec.FormatID == ImageFormat.Jpeg.Guid);
        readonly Color[] sample;
        public readonly DateTime Utc;
        public readonly byte[] Jpeg;

        GameFrame(DateTime utc, byte[] jpeg, Color[] colors)
        {
            Utc = utc;
            Jpeg = jpeg;
            sample = colors;
        }

        static void DrawScaled(Bitmap source, Bitmap target)
        {
            using (var g = Graphics.FromImage(target))
            using (var edges = new ImageAttributes())
            {
                if (source.Size == target.Size)
                {
                    g.DrawImageUnscaled(source, 0, 0);
                    return;
                }
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, new Rectangle(0, 0, target.Width, target.Height),
                    0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
            }
        }

        static byte[] Encode(Bitmap bitmap)
        {
            // A pair of noisy, square frames can exceed the attachment limit.
            foreach (long quality in new long[] { 87, 68, 45, 25 })
            using (var options = new EncoderParameters(1))
            using (var stream = new MemoryStream())
            {
                options.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                bitmap.Save(stream, JpegCodec, options);
                if (stream.Length <= MaxBytes) return stream.ToArray();
            }
            throw new InvalidOperationException("ゲーム画面が 2 MiB を超えました。ウィンドウを小さくしてください。");
        }

        public static GameFrame FromBitmap(Bitmap bitmap, DateTime utc)
        {
            if (bitmap == null) throw new ArgumentNullException("bitmap");
            double scale = Math.Min(1, (double)LongEdge / Math.Max(bitmap.Width, bitmap.Height));
            int width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
            int height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
            // Use a clean raster even at original size. Do not forward image metadata.
            using (var frame = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            using (var grid = new Bitmap(32, 18, PixelFormat.Format24bppRgb))
            {
                DrawScaled(bitmap, frame);
                DrawScaled(frame, grid);
                var colors = new Color[grid.Width * grid.Height];
                for (int y = 0; y < grid.Height; y++)
                    for (int x = 0; x < grid.Width; x++)
                        colors[y * grid.Width + x] = grid.GetPixel(x, y);
                return new GameFrame(utc, Encode(frame), colors);
            }
        }

        public bool ChangedSince(GameFrame previous)
        {
            if (previous == null) return true;
            // Ignore small HUD animations and minor changes in lighting. Compare
            // color as well as brightness so a palette change still registers.
            int changed = 0;
            for (int i = 0; i < sample.Length; i++)
            {
                Color a = sample[i], b = previous.sample[i];
                if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) >= 54)
                    changed++;
            }
            return changed * 20 >= sample.Length;
        }

        public Attachment Compose(GameFrame earlier)
        {
            byte[] data = Jpeg;
            if (earlier != null)
            {
                const int gap = 8;
                using (var first = new MemoryStream(earlier.Jpeg, false))
                using (var second = new MemoryStream(Jpeg, false))
                using (var before = new Bitmap(first))
                using (var now = new Bitmap(second))
                using (var pair = new Bitmap(Math.Max(before.Width, now.Width),
                    before.Height + gap + now.Height, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(pair))
                    {
                        g.Clear(Color.FromArgb(33, 36, 51));
                        g.DrawImageUnscaled(before, (pair.Width - before.Width) / 2, 0);
                        g.DrawImageUnscaled(now, (pair.Width - now.Width) / 2, before.Height + gap);
                    }
                    data = Encode(pair);
                }
            }
            return new Attachment { Name = "gameplay.jpg", Data = Convert.ToBase64String(data) };
        }
    }
}
