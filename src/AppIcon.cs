using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NagiDesk
{
    // The mark of the app itself: a pearl ("tama") resting in a crescent moon. It does not follow Tama's look.
    // The chat header shows this drawing. The tray, taskbar and program file show src/Tama.ico, made from it:
    // after a change here, build, run Tama.exe --icon in the repository folder and build again.
    internal static class AppIcon
    {
        internal static readonly ImageSource Picture=Vector();
        static ImageSource Vector()
        {
            var drawing=new DrawingGroup();
            using(var g=drawing.Open()){
                // Keeps the margin around the mark, as in the icon file.
                g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,256,256));Draw(g,false);
            }
            var image=new DrawingImage(drawing);image.Freeze();return image;
        }
        // The frame made for the tray size of this display, so Windows does not have to shrink a larger one.
        internal static System.Drawing.Icon Tray()
        {
            using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("Tama.ico"))
                return new System.Drawing.Icon(file,System.Windows.Forms.SystemInformation.SmallIconSize);
        }

        static Brush Glow(double x,double y,double radius,string stops)
        {
            var center=new Point(x,y);
            return new RadialGradientBrush(GradientStopCollection.Parse(stops)){Center=center,GradientOrigin=center,RadiusX=radius,RadiusY=radius};
        }
        // On a 256 unit square. Below 32 pixels the stars are left out and the pearl and the tips of the moon are larger.
        static void Draw(DrawingContext g,bool small)
        {
            var moon=Geometry.Parse(small?
                "M246.8,157.9 A124,124 0 1 1 98.1,9.2 A5,5 0 0 1 102.6,17.7 A96,96 0 1 0 238.3,153.4 A5,5 0 0 1 246.8,157.9 Z":
                "M240.2,148.2 A114,114 0 1 1 107.8,15.8 A3,3 0 0 1 110.1,21.1 A89,89 0 1 0 234.9,145.9 A3,3 0 0 1 240.2,148.2 Z");
            g.DrawGeometry(new LinearGradientBrush(GradientStopCollection.Parse("#FFE9BE,0 #F5CB8B,.4 #DB9F55,.75 #B97838,1"),
                new Point(.11,.08),new Point(.86,.96)),null,moon);
            if(!small)g.DrawGeometry(Glow(.69,.31,.66,"#D9FFE9BE,.6 #40FFDFA6,.76 #00FFDFA6,1"),null,moon);

            var center=small?new Point(174,82):new Point(170,86);double radius=small?78:72;
            foreach(var light in new[]{
                Glow(.36,.30,.82,"#FFFFFF,0 #F3F0FF,.16 #BDB9F3,.44 #7F7BD0,.75 #504E9C,1"),
                Glow(.22,.80,.42,"#A68FD3F4,0 #008FD3F4,1"),
                Glow(.76,.72,.50,"#F2FFBFD3,0 #73FFBFD3,.5 #00FFBFD3,1")})g.DrawEllipse(light,null,center,radius,radius);
            if(small)return;
            g.DrawGeometry(Brushes.White,null,Geometry.Parse("M195,44 Q196.8,62.2 215,64 Q196.8,65.8 195,84 Q193.2,65.8 175,64 Q193.2,62.2 195,44 Z"));
            g.DrawEllipse(Brushes.White,null,new Point(151,123),4,4);
            g.DrawEllipse(Brushes.White,null,new Point(210,102),3,3);
            g.DrawEllipse(Brushes.White,null,new Point(176,134),2.5,2.5);
        }
        internal static void Save(string path)
        {
            // What Windows 11 shows in the tray, taskbar and Start at display scales from 100% to 400%.
            int[] sizes={16,20,24,30,32,36,40,48,60,64,72,80,96,256};
            using(var file=new BinaryWriter(new MemoryStream())){
                file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
                int end=6+16*sizes.Length;
                foreach(int size in sizes){
                    var visual=new DrawingVisual();
                    using(var g=visual.RenderOpen()){g.PushTransform(new ScaleTransform(size/256.0,size/256.0));Draw(g,size<32);}
                    var bitmap=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
                    using(var data=new MemoryStream()){
                        png.Save(data);
                        // One byte holds the size, and 0 means 256.
                        file.Write((byte)size);file.Write((byte)size);file.Write((short)0);file.Write((short)1);file.Write((short)32);file.Write((int)data.Length);file.Write(end);
                        long next=file.BaseStream.Position;
                        file.BaseStream.Position=end;file.Write(data.ToArray());end=(int)file.BaseStream.Position;
                        file.BaseStream.Position=next;
                    }
                }
                File.WriteAllBytes(path,((MemoryStream)file.BaseStream).ToArray());
            }
        }
    }
}
