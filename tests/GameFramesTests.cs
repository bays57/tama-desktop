using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace NagiDesk
{
    internal static class GameFramesTests
    {
        static readonly DateTime Start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("GameFrames: " + label);
        }

        static GameFrame Solid(int width, int height, Color color, int seconds)
        {
            using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
                var frame = GameFrame.FromBitmap(bitmap, Start.AddSeconds(seconds));
                Check(bitmap.GetPixel(0, 0).ToArgb() == color.ToArgb(), "caller keeps unchanged bitmap");
                return frame;
            }
        }

        static void Inspect(Attachment item, Action<Bitmap> verify)
        {
            Check(item.Name == "gameplay.jpg" && Brain.IsImage(item.Name), "constant image name");
            byte[] data = Convert.FromBase64String(item.Data);
            Check(data.Length <= 2 * 1024 * 1024, "attachment size");
            using (var stream = new MemoryStream(data))
            using (var bitmap = new Bitmap(stream))
            {
                Check(bitmap.RawFormat.Guid == ImageFormat.Jpeg.Guid, "JPEG data");
                verify(bitmap);
            }
        }

        static void Changes()
        {
            var initial = Solid(320, 180, Color.Red, 0);
            Check(initial.ChangedSince(null), "first frame");
            Check(!Solid(320, 180, Color.Red, 1).ChangedSince(initial), "idle");
            Check(!Solid(320, 180, Color.FromArgb(251, 3, 4), 2).ChangedSince(initial), "minor variation");
            // These two colors have nearly identical luminance.
            Check(Solid(320, 180, Color.Green, 3).ChangedSince(initial), "large color shift");
            using (var bitmap = new Bitmap(320, 180))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Red);
                    g.FillRectangle(Brushes.White, 10, 10, 12, 12);
                }
                Check(!GameFrame.FromBitmap(bitmap, Start.AddSeconds(4)).ChangedSince(initial), "tiny HUD");
                using (var g = Graphics.FromImage(bitmap)) g.FillRectangle(Brushes.White, 0, 0, 160, 60);
                Check(GameFrame.FromBitmap(bitmap, Start.AddSeconds(5)).ChangedSince(initial), "new panel");
            }
        }

        static void Layout()
        {
            var prior = Solid(1920, 1080, Color.Red, 0);
            var latest = Solid(300, 200, Color.Blue, 4);
            Check(latest.Utc == Start.AddSeconds(4), "capture time");
            Inspect(prior.Compose(null), b => Check(b.Width == 1280 && b.Height == 720, "landscape"));
            Inspect(Solid(900, 1600, Color.Blue, 3).Compose(null),
                b => Check(b.Width == 720 && b.Height == 1280, "portrait"));
            var single = latest.Compose(null);
            Check(single.Data == Convert.ToBase64String(latest.Jpeg), "no second compression for single");
            Inspect(single, b => Check(b.Width == 300 && b.Height == 200, "no upscaling"));
            Inspect(latest.Compose(prior), delegate(Bitmap b)
            {
                Check(b.Width == 1280 && b.Height > 920, "stack and divider");
                Check(b.GetPixel(640, 360).R > 245 && b.GetPixel(640, b.Height - 100).B > 245,
                    "old above new");
                Check(b.GetPixel(20, b.Height - 100).B < 100, "center without stretching");
            });
        }

        static GameFrame Noise(int seed)
        {
            using (var image = new Bitmap(1280, 1280, PixelFormat.Format24bppRgb))
            {
                var bits = image.LockBits(new Rectangle(0, 0, image.Width, image.Height),
                    ImageLockMode.WriteOnly, image.PixelFormat);
                try
                {
                    var pixels = new byte[bits.Stride * bits.Height];
                    new Random(seed).NextBytes(pixels);
                    Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
                }
                finally { image.UnlockBits(bits); }
                return GameFrame.FromBitmap(image, Start.AddSeconds(seed));
            }
        }

        static void Main()
        {
            Changes();
            Layout();
            var before = Noise(1);
            var after = Noise(2);
            Inspect(after.Compose(before), b => Check(b.Width == 1280 && b.Height > 2560, "noisy pair"));
            Console.WriteLine("GameFramesTests passed.");
        }
    }
}
