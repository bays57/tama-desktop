using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        sealed partial class SolarReo
        {
            // Raised paws are rounded reliefs of the breast itself. Each
            // contact drives both the volume and its paint in rest-space.
            // No additional model, arm joint, toe geometry or depth offset.
            struct Contact
            {
                internal double x,y,amount;
            }
            readonly Contact[] hands=new Contact[2];
            readonly Point3D[] palms=new Point3D[2];
            readonly DrawingGroup gesture=new DrawingGroup();
            readonly PointCollection[] tucked=new PointCollection[3];
            bool lifted;
            internal Point3D Palm(int i){return palms[i];}

            internal void Init(Familiar f)
            {
                wink=f.Skin("Wink");
                tucked[0]=f.front.TextureCoordinates;
            }

            internal void Paint(DrawingContext dc,string name)
            {
                // Paint both halves of the wink onto the same face UVs.
                dc.PushTransform(new ScaleTransform(1.0/1254,1.0/1254));
                if(name=="Wink"){
                    dc.PushClip(new RectangleGeometry(new Rect(154,430,203,185)));
                    Patch(dc,"",277,550,277,550,110,125,1);
                    dc.Pop();
                }
                dc.DrawDrawing(gesture);
                dc.Pop();
            }

            static readonly Brush falloff=Feather();
            static Brush Feather()
            {
                var brush=new RadialGradientBrush(Colors.White,Colors.Transparent);
                brush.GradientStops.Insert(1,new GradientStop(Colors.White,.74));
                brush.Freeze();return brush;
            }
            // Project the reference's painted fur, pads and contact shadows
            // onto one continuous piece of skin, blending over the outer rim.
            static void Patch(DrawingContext dc,string material,double u,double v,
                double x,double y,double rx,double ry,double opacity)
            {
                if(opacity<.001)return;
                var source=Artwork(material,Look.Reo);
                var region=new Rect(x-rx,y-ry,rx*2,ry*2);
                var brush=new ImageBrush(source){
                    ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                    Viewbox=new Rect((u-rx)/1254,(v-ry)/1254,rx*2/1254,ry*2/1254),
                    Stretch=Stretch.Fill
                };
                dc.PushOpacity(opacity);
                dc.PushOpacityMask(falloff);
                dc.DrawRectangle(brush,null,region);
                dc.Pop();dc.Pop();
            }

            static double Sole(double x,double y,int i)
            {
                double side=Ease((x-363)/37);
                return Ease((x-215)/74)*Ease((605-x)/91)*Ease((y-955)/103)*(i==0?1-side:side);
            }

            // As on Tama, reuse a little of the adjacent belly for the area
            // vacated by a raised foot. Cache the three possible UV layouts.
            void Tuck(Familiar f,int mask)
            {
                if(tucked[mask]==null){
                    var uv=tucked[0].Clone();
                    for(int j=0;j<f.bones.Length;j++){
                        Bone b=f.bones[j];
                        if(b.y<955||b.x<215||b.x>605)continue;
                        double w=((mask&1)!=0?Sole(b.x,b.y,0):0)+((mask&2)!=0?Sole(b.x,b.y,1):0);
                        uv[j]=new Point(b.x/1254,(b.y-w*(b.y-941)*.80)/1254);
                    }
                    uv.Freeze();tucked[mask]=uv;
                }
                if(f.front.TextureCoordinates!=tucked[mask])
                    f.face.TextureCoordinates=f.front.TextureCoordinates=tucked[mask];
            }

            void Hands(Familiar f,double t,double age)
            {
                int mask=0;
                bool wasLifted=lifted;
                for(int i=0;i<2;i++){
                    bool left=i==0;
                    double s=left?-1:1;
                    double fold=left?cross:cross*Ease((age-.26)/.54);
                    double show=left?0:wave;
                    double a=Math.Max(show,Math.Max(fold,Math.Max(hero,cheer)));
                    if(a>.045)mask|=1<<i;
                    double x=left?326:459,y=left?1081:1095;
                    // Different paths for the leading paw and the tucked one.
                    double ax=left?151:601,ay=left?694:746;
                    if(show>0){ax=700-42*swing;ay=712+14*Math.Sin(8.15*age+.7);}
                    if(hero>0){ax=left?135:578;ay=left?598:819;}
                    if(fold>0){ax=left?330:399;ay=left?800:857;}
                    if(cheer>0)ay+=9*Math.Sin(11*t+s);
                    double arc=4*a*(1-a);
                    hands[i]=new Contact{x=x+(ax-x)*a+s*36*arc,y=y+(ay-y)*a-58*arc,amount=a};
                }
                lifted=mask!=0;
                // With both palms raised, the nearer hind foot shows through
                // under the belly. Keep that small lobe and its original pads.
                Tuck(f,mask==3?1:mask);
                if(wasLifted||lifted){
                    using(var d=gesture.Open()){
                        double together=Ease((Math.Min(hands[0].amount,hands[1].amount)-.59)/.34)*cross;
                        for(int i=0;i<2;i++){
                            var h=hands[i];
                            double visible=Ease((h.amount-.05)/.35)*(1-together);
                            if(i==1&&hero>0)
                                Patch(d,"Fold",375,856,h.x,h.y,94,81,visible);
                            else if(i==0)
                                Patch(d,"Paws",156,689,h.x,h.y,110,114,visible);
                            else
                                Patch(d,"Paws",611,735,h.x,h.y,115,116,visible);
                        }
                        if(together>0)
                            Patch(d,"Fold",323,842,(hands[0].x+hands[1].x)*.5,(hands[0].y+hands[1].y)*.5,200,123,together);
                    }
                }
                for(int i=0;i<2;i++)palms[i]=f.FacePoint(hands[i].x,hands[i].y,0);
            }

            void Raise(ref Bone b,ref double x,ref double y,ref double z)
            {
                for(int i=0;i<2;i++){
                    var h=hands[i];
                    if(h.amount<.001)continue;
                    if(b.y>955&&b.x>215&&b.x<605){
                        double tuck=h.amount;
                        if(i==1&&hands[0].amount>.045){
                            x+=55*b.nearFoot*tuck;
                            y-=9*b.nearFoot*tuck;
                            tuck=0;
                        }
                        double underside=1095-.00072*(b.x-412)*(b.x-412);
                        y-=tuck*Sole(b.x,b.y,i)*Math.Max(0,b.y-underside)*.84;
                    }
                    double u=(b.x-h.x)/116,v=(b.y-h.y)/124;
                    double r2=u*u+v*v;
                    if(r2>4.8)continue;
                    // Keep the far surface fixed and feather into the shoulder.
                    double bulge=h.amount*Ease((b.z-28)/159)*Math.Exp(-1.8*r2);
                    z+=bulge*(100+cross*(i==0?-56:35));
                    x+=bulge*(i==0?-7:7);
                    if(i==0&&hero>0)x-=hero*60*Ease((222-b.x)/94)*Math.Exp(-r2*.62);
                    y-=bulge*7;
                }
            }
        }
    }
}
