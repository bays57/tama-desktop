using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NagiDesk
{
    // The mark of the app: a pearl ("tama") resting in a crescent moon for たま, in either body, and in a solar flare for れお.
    // The chat header shows the drawing. The tray shows src/Tama.ico or src/Reo.ico, made from it, and the program file always
    // has the first. After a change here, build, run Tama.exe --icon in the repository folder and build again.
    internal sealed class AppIcon
    {
        internal static readonly AppIcon Tama=new AppIcon("Tama.ico",Moon),Reo=new AppIcon("Reo.ico",Flare);
        internal static AppIcon For(Look look){return look==Look.Reo?Reo:Tama;}

        readonly string name;
        readonly Action<DrawingContext,bool> draw;
        internal readonly ImageSource Picture;
        AppIcon(string name,Action<DrawingContext,bool> draw){this.name=name;this.draw=draw;Picture=Vector();}
        ImageSource Vector()
        {
            var drawing=new DrawingGroup();
            using(var g=drawing.Open()){
                // Keeps the margin around the mark, as in the icon file.
                g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,256,256));draw(g,false);
            }
            var image=new DrawingImage(drawing);image.Freeze();return image;
        }
        // The frame made for the tray size of this display, so Windows does not have to shrink a larger one.
        internal System.Drawing.Icon Tray()
        {
            using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                return new System.Drawing.Icon(file,System.Windows.Forms.SystemInformation.SmallIconSize);
        }
        // As the icon of a window, for the taskbar and title bars. WPF would make one from Picture with dark edges, but takes
        // frames of the exact sizes as they are. A TIFF file can hold both.
        internal ImageSource Window()
        {
            var sizes=new TiffBitmapEncoder();var file=new MemoryStream();
            foreach(var size in new[]{System.Windows.Forms.SystemInformation.IconSize,System.Windows.Forms.SystemInformation.SmallIconSize})
                sizes.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(Render(size.Width),PixelFormats.Bgra32,null,0)));
            sizes.Save(file);file.Position=0;
            return BitmapFrame.Create(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        }

        static RadialGradientBrush Glow(double x,double y,double radius,string stops)
        {
            var center=new Point(x,y);
            return new RadialGradientBrush(GradientStopCollection.Parse(stops)){Center=center,GradientOrigin=center,RadiusX=radius,RadiusY=radius};
        }
        // On a 256 unit square. Below 32 pixels the stars are left out, the pearl is larger, and the tips are blunter and fewer.
        static void Moon(DrawingContext g,bool small)
        {
            var moon=Geometry.Parse(small?
                "M246.8,157.9 A124,124 0 1 1 98.1,9.2 A5,5 0 0 1 102.6,17.7 A96,96 0 1 0 238.3,153.4 A5,5 0 0 1 246.8,157.9 Z":
                "M240.2,148.2 A114,114 0 1 1 107.8,15.8 A3,3 0 0 1 110.1,21.1 A89,89 0 1 0 234.9,145.9 A3,3 0 0 1 240.2,148.2 Z");
            g.DrawGeometry(new LinearGradientBrush(GradientStopCollection.Parse("#FFE9BE,0 #F5CB8B,.4 #DB9F55,.75 #B97838,1"),
                new Point(.11,.08),new Point(.86,.96)),null,moon);
            if(!small)g.DrawGeometry(Glow(.69,.31,.66,"#D9FFE9BE,.6 #40FFDFA6,.76 #00FFDFA6,1"),null,moon);
            Pearl(g,small,"#FFFFFF,0 #F3F0FF,.16 #BDB9F3,.44 #7F7BD0,.75 #504E9C,1","#A68FD3F4,0 #008FD3F4,1","#F2FFBFD3,0 #73FFBFD3,.5 #00FFBFD3,1");
        }
        static void Flare(DrawingContext g,bool small)
        {
            var flame=Geometry.Parse(small?
                "M215.6,171.3 C204.6,204.6 190.2,235.2 150.9,253.9 C157.3,240.9 162.8,227.6 158.3,221.2 C112.4,227.8 68.9,238.8 24.9,203.8 C39.4,203.8 53.8,203.0 57.5,196.1 C31.5,157.7 2.5,123.4 14.6,68.5 C21.0,81.6 28.1,94.1 35.9,94.5 C58.2,55.6 75.9,15.9 126.5,1.4 A96,96 0 1 0 215.6,171.3 Z":
                "M217.4,163.2 C211.8,191.3 205.0,220.0 168.4,245.2 C177.0,229.8 182.5,214.5 177.2,209.3 C144.8,224.5 116.6,249.1 62.7,233.4 C80.1,230.3 95.4,224.9 96.1,217.5 C63.9,202.0 26.9,195.7 5.0,144.0 C18.4,155.5 32.3,164.0 38.5,159.9 C30.1,125.0 11.6,92.5 37.9,42.8 C37.4,60.5 39.6,76.6 46.7,78.8 C68.5,50.3 82.0,15.4 137.1,4.3 C134.9,6.0 132.8,7.7 130.8,9.4 A89,89 0 1 0 217.4,163.2 Z");
            g.DrawGeometry(new LinearGradientBrush(GradientStopCollection.Parse("#FFE9A6,0 #FFBE4E,.27 #F67A38,.57 #CF2B35,1"),
                new Point(.16,.07),new Point(.95,.97)),null,flame);
            if(!small){
                var heat=Glow(170,86,150,"#C7FFE48F,.6 #4DFFD067,.75 #00FFD067,1");heat.MappingMode=BrushMappingMode.Absolute;
                g.DrawGeometry(heat,null,flame);
            }
            Pearl(g,small,"#FFFFFF,0 #FFE4DE,.15 #FF7F78,.42 #D42A4C,.72 #94204F,1","#D9FFB24D,0 #00FFB24D,1","#E68A5AE6,0 #6B8A5AE6,.5 #008A5AE6,1");
        }
        // Both have the same pearl. Its body, the light at the lower left and the one at the lower right are in the colours of the character.
        static void Pearl(DrawingContext g,bool small,string body,string left,string right)
        {
            var center=small?new Point(174,82):new Point(170,86);double radius=small?78:72;
            foreach(var light in new[]{Glow(.36,.30,.82,body),Glow(.22,.80,.42,left),Glow(.76,.72,.50,right)})
                g.DrawEllipse(light,null,center,radius,radius);
            if(small)return;
            g.DrawGeometry(Brushes.White,null,Geometry.Parse("M195,44 Q196.8,62.2 215,64 Q196.8,65.8 195,84 Q193.2,65.8 175,64 Q193.2,62.2 195,44 Z"));
            g.DrawEllipse(Brushes.White,null,new Point(151,123),4,4);
            g.DrawEllipse(Brushes.White,null,new Point(210,102),3,3);
            g.DrawEllipse(Brushes.White,null,new Point(176,134),2.5,2.5);
        }
        internal static void Save(string folder)
        {
            foreach(var icon in new[]{Tama,Reo})File.WriteAllBytes(Path.Combine(folder,icon.name),icon.Frames());
        }
        BitmapSource Render(int size)
        {
            var visual=new DrawingVisual();
            using(var g=visual.RenderOpen()){g.PushTransform(new ScaleTransform(size/256.0,size/256.0));draw(g,size<32);}
            var bitmap=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);return bitmap;
        }
        byte[] Frames()
        {
            // What Windows 11 shows in the tray, taskbar and Start at display scales from 100% to 400%.
            int[] sizes={16,20,24,30,32,36,40,48,60,64,72,80,96,256};
            using(var file=new BinaryWriter(new MemoryStream())){
                file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
                int end=6+16*sizes.Length;
                foreach(int size in sizes){
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Render(size)));
                    using(var data=new MemoryStream()){
                        png.Save(data);
                        // One byte holds the size, and 0 means 256.
                        file.Write((byte)size);file.Write((byte)size);file.Write((short)0);file.Write((short)1);file.Write((short)32);file.Write((int)data.Length);file.Write(end);
                        long next=file.BaseStream.Position;
                        file.BaseStream.Position=end;file.Write(data.ToArray());end=(int)file.BaseStream.Position;
                        file.BaseStream.Position=next;
                    }
                }
                return ((MemoryStream)file.BaseStream).ToArray();
            }
        }
    }
}
