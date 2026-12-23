using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        sealed partial class SolarReo
        {
            // The painted feet belong to the coat only while all of them rest in their places. As soon as one
            // leaves, the coat is drawn without feet and every paw lies on it as a piece of its own, cut out of
            // the paintings by art/build_limbs.py. A piece moves and turns as a whole. It is never pulled out
            // of shape, and a front paw is either on the ground or raised, never both.
            const int Cell=256;
            const int Far=0,Near=1,Rear=2,Raised=3,Folded=5,Dimple=7;
            static readonly Point[] Home={new Point(316,1066),new Point(485,1066),new Point(963,1056)};

            sealed class Limb
            {
                readonly MeshGeometry3D mesh=new MeshGeometry3D();
                internal readonly Point[] shape;
                internal readonly Point3D[] placed;
                readonly DrawingBrush shade,paint;

                internal Limb(Model3DGroup parent,BitmapSource atlas,Int32Rect part)
                {
                    int width=part.Width,height=part.Height;
                    var pixels=new byte[width*height*4];
                    atlas.CopyPixels(part,pixels,width*4,0);
                    // A net over the painted part. Its empty margin would hide what is drawn later.
                    const int step=16;
                    int n=(width+step-1)/step,m=(height+step-1)/step;
                    var number=new int[(n+1)*(m+1)];
                    var points=new System.Collections.Generic.List<Point>();
                    for(int j=0;j<m;j++)for(int i=0;i<n;i++){
                        if(!Painted(pixels,width,height,i*step,j*step,step))continue;
                        var corner=new int[4];
                        for(int k=0;k<4;k++){
                            int a=i+k%2,b=j+k/2,at=b*(n+1)+a;
                            if(number[at]==0){
                                double x=Math.Min(width,a*step),y=Math.Min(height,b*step);
                                points.Add(new Point(x-width/2,y-height/2));number[at]=points.Count;
                                mesh.TextureCoordinates.Add(new Point(x/width,y/height));
                            }
                            corner[k]=number[at]-1;
                        }
                        foreach(int k in new[]{0,2,1,1,2,3})mesh.TriangleIndices.Add(corner[k]);
                    }
                    shape=points.ToArray();placed=new Point3D[shape.Length];
                    // The same two passes as the coat in Skin: a dark lit base and the painted colour on top.
                    var dark=(byte[])pixels.Clone();
                    for(int p=0;p<pixels.Length;p+=4){
                        dark[p]=23;dark[p+1]=20;dark[p+2]=22;
                        for(int c=0;c<3;c++)pixels[p+c]=(byte)(pixels[p+c]*237/255);
                    }
                    shade=Print(dark,width,height);paint=Print(pixels,width,height);
                    var fur=new MaterialGroup();
                    fur.Children.Add(new DiffuseMaterial(shade));fur.Children.Add(new EmissiveMaterial(paint));
                    parent.Children.Add(new GeometryModel3D(mesh,fur));
                }
                static bool Painted(byte[] pixels,int width,int height,int x,int y,int step)
                {
                    for(int j=Math.Max(0,y-1);j<Math.Min(height,y+step+1);j++)
                        for(int i=Math.Max(0,x-1);i<Math.Min(width,x+step+1);i++)if(pixels[(j*width+i)*4+3]>0)return true;
                    return false;
                }
                static DrawingBrush Print(byte[] pixels,int width,int height)
                {
                    var art=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);art.Freeze();
                    var box=new Rect(0,0,1,1);var image=new ImageDrawing(art,box);image.Freeze();
                    var brush=new DrawingBrush(image){ViewportUnits=BrushMappingMode.Absolute,Viewport=box,Stretch=Stretch.Fill};
                    RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);return brush;
                }
                // The pivot goes to the posed point "at". The depth follows the coat around the rest point x, y.
                internal void Place(Familiar f,Point3D at,double x,double y,double turn,double over,double show)
                {
                    if(show<.01){Hide();return;}
                    paint.Opacity=shade.Opacity=show;
                    double c=Math.Cos(turn*Math.PI/180),s=Math.Sin(turn*Math.PI/180);
                    for(int i=0;i<shape.Length;i++){
                        double u=shape[i].X*c-shape[i].Y*s,v=shape[i].X*s+shape[i].Y*c;
                        placed[i]=new Point3D(at.X+u,at.Y-v,f.FacePoint(x+u,y+v,over).Z);
                    }
                    mesh.Positions=new Point3DCollection(placed);
                }
                internal void Hide(){if(mesh.Positions.Count>0)mesh.Positions=new Point3DCollection();}
                internal double Shown{get{return mesh.Positions.Count==0?0:paint.Opacity;}}
            }

            // A place in the rest pose of the painting. "up" is 1 for a raised paw, "tucked" for a folded one.
            struct Spot
            {
                internal double x,y,turn,up,tucked;
                internal static Spot Sum(Spot a,Spot b,double k)
                {
                    return new Spot{x=a.x+b.x*k,y=a.y+b.y*k,turn=a.turn+b.turn*k,up=a.up+b.up*k,tucked=a.tucked+b.tucked*k};
                }
            }

            readonly Limb[] limbs=new Limb[8];
            readonly Spot[] shown=new Spot[3],drift=new Spot[3];
            readonly Point3D[] palms=new Point3D[2];
            GeometryModel3D coat;
            Material bare;
            bool loose;
            string gesture;
            double posed=double.NaN,acted,sag;
            internal Point3D Palm(int i){return palms[i];}

            internal void Init(Familiar f)
            {
                wink=f.Skin("Wink");bare=f.Skin("Bare");
                coat=(GeometryModel3D)f.root.Children[0];
                var atlas=Artwork("Limbs",Look.Reo);
                // From back to front, as in Hands. The right paw folds over the left one.
                foreach(int i in new[]{Rear,Far,Dimple,Raised,Folded,Near,Raised+1,Folded+1})
                    limbs[i]=new Limb(f.root,atlas,i==Dimple?new Int32Rect(848,Cell,400,246):new Int32Rect(i*Cell,0,Cell,Cell));
            }

            internal void Paint(DrawingContext dc,string name)
            {
                dc.PushTransform(new ScaleTransform(1.0/1254,1.0/1254));
                if(name=="Wink"){
                    // Paint both halves of the wink onto the same face UVs.
                    dc.PushClip(new RectangleGeometry(new Rect(154,430,203,185)));
                    Patch(dc,277,550,110,125);
                    dc.Pop();
                }else if(name=="Bare"){
                    var under=new CroppedBitmap(Artwork("Limbs",Look.Reo),new Int32Rect(0,Cell,832,148));
                    dc.DrawImage(under,new Rect(232,984,832,148));
                }
                dc.Pop();
            }

            static readonly Brush falloff=Feather();
            static Brush Feather()
            {
                var brush=new RadialGradientBrush(Colors.White,Colors.Transparent);
                brush.GradientStops.Insert(1,new GradientStop(Colors.White,.74));
                brush.Freeze();return brush;
            }
            // Copy a round part of the calm face, blending over the outer rim.
            static void Patch(DrawingContext dc,double x,double y,double rx,double ry)
            {
                var region=new Rect(x-rx,y-ry,rx*2,ry*2);
                var brush=new ImageBrush(Artwork("",Look.Reo)){
                    ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                    Viewbox=new Rect(region.X/1254,region.Y/1254,region.Width/1254,region.Height/1254),
                    Stretch=Stretch.Fill
                };
                dc.PushOpacityMask(falloff);
                dc.DrawRectangle(brush,null,region);
                dc.Pop();
            }

            // The edge of the body behind the painted feet, and their soles, as in art/build_limbs.py: x, edge, sole.
            static readonly double[] Underside={
                258,1080,1080, 264,1080.5,1088, 272,1081.5,1095, 280,1083,1101, 290,1085,1106, 300,1087,1109,
                312,1088.5,1111, 326,1090,1112, 340,1092,1112, 352,1092.5,1110, 362,1093,1106, 370,1093.5,1101,
                378,1094,1095, 393,1094.5,1095, 408,1095,1096, 414,1095.5,1098, 420,1095.5,1105, 427,1096,1110,
                436,1096.5,1115, 448,1097,1118, 462,1097.5,1119, 478,1098,1119, 494,1099,1118, 508,1099,1116,
                522,1099.5,1113, 536,1100,1108, 548,1100.5,1103, 556,1101,1101, 908,1071.5,1071.5, 918,1070,1077,
                928,1068.5,1081, 940,1066.5,1084, 954,1064.5,1085, 968,1063,1084, 980,1061.5,1081, 990,1060,1077,
                998,1057.5,1071, 1004,1054,1063, 1009,1049.5,1055, 1013,1044.5,1047, 1018,1039,1039};
            // Without painted feet the underside is folded up to its edge. This is how far a point moves.
            static double Lobe(double x,double y)
            {
                if(y<965||x<258||x>1018||x>556&&x<908)return 0;
                int i=3;
                while(Underside[i]<x)i+=3;
                double k=(x-Underside[i-3])/(Underside[i]-Underside[i-3]);
                double edge=Underside[i-2]+(Underside[i+1]-Underside[i-2])*k,sole=Underside[i-1]+(Underside[i+2]-Underside[i-1])*k;
                return Math.Max(0,y-edge+70)*(sole-edge)/(70+sole-edge);
            }

            // Where the gestures want the paws. Follow them exactly, but when a gesture is broken off
            // or starts again, let the paws come back over a few frames.
            void Follow(double t,string mood,double age,Spot[] goal)
            {
                double dt=t-posed;posed=t;
                double keep=dt>0&&dt<.25?Math.Exp(-13*dt):0;
                bool turn=mood!=gesture||age<acted;gesture=mood;acted=age;
                for(int i=0;i<3;i++){
                    drift[i]=Spot.Sum(new Spot(),turn?Spot.Sum(shown[i],goal[i],-1):drift[i],keep);
                    shown[i]=Spot.Sum(goal[i],drift[i],1);
                }
            }

            Spot Front(Familiar f,int i,double t,double age)
            {
                bool left=i==0;
                double s=left?-1:1;
                double fold=left?cross:cross*Ease((age-.26)/.54);
                double show=left?0:wave;
                double a=Math.Max(show,Math.Max(fold,Math.Max(hero,cheer)));
                var spot=new Spot{x=Home[i].X+f.reach+s*1.6*f.step+(left?-46:104)*proud,
                    y=Home[i].Y+Tread(f.extend)-s*.7*f.step-4*proud,turn=(left?7:-5)*proud,up=a,tucked=fold>0?1:0};
                if(a<=0)return spot;
                // Different paths for the leading paw and the tucked one.
                double ax=left?151:601,ay=left?694:746,turn=0;
                if(show>0){ax=700-42*swing;ay=712+14*Math.Sin(8.15*age+.7);turn=5-11*swing;}
                // The hero keeps his other paw at his chest, just as it is.
                if(hero>0){ax=left?66:566;ay=left?584:826;turn=left?-38:-6;if(!left)spot.up=0;}
                if(fold>0){ax=left?330:399;ay=left?800:857;}
                if(cheer>0){ay+=9*Math.Sin(11*t+s);turn=s*4+3*Math.Sin(11*t+s);}
                double arc=4*a*(1-a);
                spot.x+=(ax-spot.x)*a+s*36*arc;
                spot.y+=(ay-spot.y)*a-58*arc;
                spot.turn+=(turn-spot.turn)*a;
                return spot;
            }
            // The feet stay close to the fur, whether they hang down or are drawn up.
            static double Tread(double down){return .4*down;}

            void Hands(Familiar f,double t,string mood,double age)
            {
                var goal=new[]{Front(f,0,t,age),Front(f,1,t,age),new Spot{
                    x=Home[Rear].X+.45*f.extend-f.step+12*hero,y=Home[Rear].Y+.53*Tread(f.extend)+.4*f.step-6*roar,turn=6*hero}};
                Follow(t,mood,age,goal);
                bool away=hold>0;
                // The belly rounds out where it no longer rests on the front paws.
                sag=8*(shown[0].up+shown[1].up)+8*hero;
                for(int i=0;i<3;i++){
                    var p=shown[i];
                    away|=p.up>.004||Math.Abs(p.x-Home[i].X)+Math.Abs(p.y-Home[i].Y)+Math.Abs(p.turn)>.6;
                }
                if(loose!=away){loose=away;coat.Material=loose?bare:f.awake;}
                for(int i=0;i<3;i++){
                    var p=shown[i];
                    double held=hold*(1-Sat(p.up*4));
                    if(held>0)Lead(i,held,ref p);
                    // Height above the coat. Whatever is drawn later has to lie well above what it can cover.
                    double over=i==Near?18+Math.Min(40,Math.Abs(p.x-Home[i].X)+Math.Abs(p.y-Home[i].Y)):12,top=i==0?34:82;
                    // The folded underside does not take the paws along.
                    var at=f.FacePoint(p.x,p.y,over);if(loose)at.Y-=Lobe(p.x,p.y);
                    if(held>0)Tie(f,i,held,ref at,ref p);
                    if(i<2)palms[i]=at+new Vector3D(0,0,(top-over)*p.up);
                    if(!loose)continue;
                    // The paw turns its palm up on the way: the palm covers the foot, then the foot disappears.
                    double turned=Ease((p.up-.2)/.14);
                    limbs[i].Place(f,at+new Vector3D(0,18*turned,0),p.x,p.y-18*turned,p.turn,over,1-Ease((p.up-.3)/.1));
                    if(i==Rear)continue;
                    limbs[Raised+i].Place(f,at,p.x,p.y,p.turn,top,turned*(p.tucked>.99?0:1));
                    limbs[Folded+i].Place(f,at,p.x,p.y,p.turn,top+4,turned*Sat(p.tucked));
                }
                double together=Ease((Math.Min(shown[0].up*shown[0].tucked,shown[1].up*shown[1].tucked)-.55)/.4);
                if(loose)limbs[Dimple].Place(f,f.FacePoint(364,828,0),364,828,0,8,together);
                if(!loose)foreach(var limb in limbs)limb.Hide();
            }
        }
    }
}
