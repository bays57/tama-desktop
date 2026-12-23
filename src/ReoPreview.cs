using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NagiDesk
{
    // Render the desktop character at the same gesture ages used in the app.
    internal static class ReoPreview
    {
        const int Fps=24, Rest=9;
        static readonly double[] Peak={1.50,1.25,1.55,1.25};

        static Grid Stage()
        {
            var light=new RadialGradientBrush(Chat.B("#2F4263").Color,Chat.B("#121D33").Color){
                Center=new Point(.5,.46),GradientOrigin=new Point(.5,.41),RadiusX=.50,RadiusY=.46
            };
            light.GradientStops.Add(new GradientStop(Chat.B("#1B2B47").Color,.72));
            light.Freeze();
            return new Grid{Background=light,ClipToBounds=true};
        }

        static Familiar Actor(Grid stage,double side,double y)
        {
            var pet=new Familiar(Look.Reo){Width=side,Height=side,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,RenderTransform=new TranslateTransform(-4,y)};
            stage.Children.Add(pet);
            return pet;
        }

        static Border Divider(bool horizontal)
        {
            var clear=Color.FromArgb(0,163,190,224);
            var line=new LinearGradientBrush(clear,clear,horizontal?0:90);
            line.GradientStops.Add(new GradientStop(Color.FromArgb(68,163,190,224),.5));
            var bar=new Border{Background=line};
            if(horizontal)bar.Height=1;else bar.Width=1;
            Grid.SetRowSpan(bar,2);Grid.SetColumnSpan(bar,2);
            return bar;
        }

        internal static void Poses(string path)
        {
            var sheet=new Grid();
            for(int i=0;i<2;i++){
                sheet.ColumnDefinitions.Add(new ColumnDefinition());
                sheet.RowDefinitions.Add(new RowDefinition());
            }
            int first=Rest;
            for(int i=0;i<Peak.Length;i++){
                string act=Familiar.ReoActs[i];
                var cell=Stage();
                Grid.SetRow(cell,i/2);Grid.SetColumn(cell,i%2);sheet.Children.Add(cell);
                var pet=Actor(cell,356,-16);
                pet.Animate(first/(double)Fps+Peak[i],0,0,act,Peak[i]);
                first+=Frames(act)+Rest;
                var label=Chat.Label(Familiar.ReoNames[i],18,"#FFE4B6",true);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                label.VerticalAlignment=VerticalAlignment.Bottom;
                label.Margin=new Thickness(0,0,0,20);
                cell.Children.Add(label);
            }
            sheet.Children.Add(Divider(true));sheet.Children.Add(Divider(false));
            Preview.Render(sheet,784,736,path,2);
        }

        static int Frames(string act){return (int)Math.Round(Familiar.ReoDuration(act)*Fps);}

        internal static void Motion(string folder)
        {
            Directory.CreateDirectory(folder);
            var stage=Stage();
            var pet=Actor(stage,336,0);
            int frame=0;
            // Local gesture age resets, while blinking, breathing and light use
            // one continuous clock. Nine quiet frames precede each gesture.
            foreach(string act in Familiar.ReoActs){
                RenderRun(stage,pet,folder,ref frame,"idle",Rest);
                RenderRun(stage,pet,folder,ref frame,act,Frames(act));
            }
            RenderRun(stage,pet,folder,ref frame,"idle",10);
        }

        static void RenderRun(Grid stage,Familiar pet,string folder,ref int frame,string act,int count)
        {
            for(int i=0;i<count;i++,frame++){
                pet.Animate(frame/(double)Fps,0,0,act,i/(double)Fps);
                string file="f"+frame.ToString("000",CultureInfo.InvariantCulture)+".png";
                Preview.Render(stage,360,360,Path.Combine(folder,file),1.5);
            }
        }
    }
}
