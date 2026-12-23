using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NagiDesk
{
    internal static class Preview
    {
        public static void Render(FrameworkElement w, int width, int height, string path, double scale)
        {
            var size=new Size(width,height);
            w.Width=width;w.Height=height;w.Measure(size);w.Arrange(new Rect(size));w.UpdateLayout();
            var img = new RenderTargetBitmap((int)(width*scale),(int)(height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            img.Render(w);
            var png = new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
            using(var file=File.Create(path)) png.Save(file);
        }
        // Render a short silent loop using the live rig, for a preview outside Windows.
        public static void Frames(string folder)
        {
            Directory.CreateDirectory(folder);
            var sky=new RadialGradientBrush(Color.FromRgb(73,78,116),Color.FromRgb(26,32,56));
            sky.RadiusX=.73;sky.RadiusY=.75;sky.Center=sky.GradientOrigin=new Point(.43,.43);
            var canvas=new Grid{Background=sky};
            var actor=new Familiar {Width=360,Height=360};
            canvas.Children.Add(actor);
            for(int i=0;i<180;i++){
                double t=i/20.0;
                string mood="idle";double age=0;
                if(t>=.65&&t<2.52){mood="thinkpose";age=(t-.65)*2;}
                if(t>=2.9&&t<4.9){mood="happy";age=(t-2.9)*1.86;}
                if(t>=5.2&&t<6.3){mood="speak";age=t-5.2;}
                if(t>=6.6&&t<8.65){mood="sleep";age=Math.Min(t-6.6,8.65-t);}
                actor.Animate(Math.Sin(Math.PI*t/9)*4.8,.24*Math.Sin(t*2*Math.PI/9),-.13,mood,age);
                Render(canvas,400,384,Path.Combine(folder,"f"+i.ToString("000")+".png"),1.5);
            }
        }
        public static void Details(string path,Look look)
        {
            bool dragon=look==Look.Dragon;
            var canvas=new Grid{Background=new SolidColorBrush(Color.FromRgb(33,47,64))};
            var moods=new[]{"idle","speak","happy","thinkpose","spin","spin","spin","sleep"};
            for(int k=0;k<4;k++)canvas.ColumnDefinitions.Add(new ColumnDefinition());
            for(int k=0;k<2;k++)canvas.RowDefinitions.Add(new RowDefinition());
            for(int i=0;i<8;i++) {
                var host=new Grid{ClipToBounds=true};
                var pet=new Familiar(look);pet.Animate(.5,0,0,moods[i],i==1?.16:i==4?.39:i==5?.58:i==6?.91:1.08);
                if(i<4)pet.RenderTransform=dragon?new MatrixTransform(3.15,0,0,3.15,-258,-50):new MatrixTransform(2.73,0,0,2.73,-130,-292);
                host.Children.Add(pet);Grid.SetColumn(host,i%4);Grid.SetRow(host,i/4);canvas.Children.Add(host);
            }
            Render(canvas,1440,720,path,1);
        }
        public static void Sheet(string path,Look look)
        {
            var canvas = new Grid { Background = new LinearGradientBrush(Color.FromRgb(44,51,78),Color.FromRgb(26,32,56),90) };
            string[] moods={"idle","happy","thinkpose","sleep"};
            string[] labels={"いつもの顔","うれしい","考え中","おやすみ"};
            for(int i=0;i<moods.Length;i++) {
                canvas.ColumnDefinitions.Add(new ColumnDefinition());
                var stack=new StackPanel {Margin=new Thickness(0,12,0,0)};
                var r=new Familiar(look){Width=292,Height=292};
                r.Animate(i==1?1.37:.5,0,0,moods[i],1.08);
                stack.Children.Add(r);
                var caption=Chat.Label(labels[i],15,"#F2DABC",true);
                caption.HorizontalAlignment=HorizontalAlignment.Center;
                caption.Margin=new Thickness(0,10,0,0);stack.Children.Add(caption);
                Grid.SetColumn(stack,i);canvas.Children.Add(stack);
            }
            Render(canvas,1216,364,path,1.5);
        }
    }
}
