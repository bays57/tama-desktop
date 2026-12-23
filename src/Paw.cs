using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        // A separate articulated forepaw for poses that reveal its underside.
        // The original paw and raised paw are never visible together.
        sealed class Paw
        {
            internal readonly Model3DGroup group=new Model3DGroup();
            readonly Model3DGroup hand=new Model3DGroup();
            readonly GeometryModel3D arm;
            readonly Material fur,beans;
            readonly AxisAngleRotation3D tilt=new AxisAngleRotation3D(new Vector3D(1,0,0),0);
            readonly AxisAngleRotation3D wrist=new AxisAngleRotation3D(new Vector3D(0,0,1),0);
            readonly TranslateTransform3D move=new TranslateTransform3D();
            readonly ScaleTransform3D size=new ScaleTransform3D();
            static Material Finish(string top,string middle,string edge){
                var gradient=new RadialGradientBrush{
                    GradientOrigin=new Point(.32,.21),Center=new Point(.45,.45),
                    RadiusX=.61,RadiusY=.59
                };
                gradient.GradientStops.Add(new GradientStop(Chat.B(top).Color,0));
                gradient.GradientStops.Add(new GradientStop(Chat.B(middle).Color,.60));
                gradient.GradientStops.Add(new GradientStop(Chat.B(edge).Color,1));
                gradient.Freeze();
                return Opaque(gradient);
            }
            static GeometryModel3D Ball(Material finish,double x,double y,double z,double rx,double ry,double rz){
                const int m=24,n=16;
                var mesh=new MeshGeometry3D();
                for(int j=0;j<=n;j++){
                    double a=Math.PI*(j/(double)n-.5);
                    for(int i=0;i<=m;i++){
                        double u=Math.PI*2*i/m,dx=Math.Cos(a)*Math.Sin(u),dy=Math.Sin(a);
                        mesh.Positions.Add(new Point3D(x+rx*dx,y+ry*dy,z+rz*Math.Cos(a)*Math.Cos(u)));
                        mesh.TextureCoordinates.Add(new Point((dx+1)*.5,(1-dy)*.5));
                        if(i==m||j==n)continue;
                        int p=j*(m+1)+i;
                        foreach(int k in new[]{p,p+1,p+m+1,p+1,p+m+2,p+m+1})mesh.TriangleIndices.Add(k);
                    }
                }
                mesh.Freeze();
                return new GeometryModel3D(mesh,finish);
            }
            internal Paw(bool red){
                fur=red?Finish("#FFFBF2","#F3E2CF","#D9A78E"):Finish("#FFFAF9","#F1DEDF","#CFB6BF");
                beans=red?Finish("#FFC0B4","#E8847C","#C25A58"):Finish("#FFE1DC","#F0B8B6","#D99095");
                arm=Ball(fur,0,0,0,1,1,1);
                group.Children.Add(arm);
                hand.Children.Add(Ball(fur,0,0,0,72,77,65));
                hand.Children.Add(Ball(beans,0,-16,61,28,20,8));
                hand.Children.Add(Ball(beans,-32,16,56,11,14,7));
                hand.Children.Add(Ball(beans,0,29,59,12,15,8));
                hand.Children.Add(Ball(beans,32,16,56,11,14,7));
                var xform=new Transform3DGroup();
                xform.Children.Add(new RotateTransform3D(tilt));
                xform.Children.Add(new RotateTransform3D(wrist));
                xform.Children.Add(size);xform.Children.Add(move);hand.Transform=xform;
                group.Children.Add(hand);
            }
            internal void Pose(Point3D shoulder,Point3D palm,double swing,double amount){
                var reach=palm-shoulder;
                double len=Math.Max(.01,reach.Length);
                var u=new Vector3D(0,1,0);
                var axis=Vector3D.CrossProduct(u,reach);
                if(axis.LengthSquared<1e-6)axis=new Vector3D(1,0,0);
                var elbow=new Transform3DGroup();
                double radius=51*Ease(amount/.64);
                elbow.Children.Add(new ScaleTransform3D(radius,len*.55,radius));
                elbow.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Vector3D.AngleBetween(u,reach))));
                var mid=shoulder+reach*.5;
                elbow.Children.Add(new TranslateTransform3D(mid.X,mid.Y,mid.Z));arm.Transform=elbow;
                wrist.Angle=amount*(swing*24-8);tilt.Angle=75*(1-amount)-11;
                size.ScaleX=size.ScaleY=size.ScaleZ=.75+.18*amount;
                move.OffsetX=palm.X;move.OffsetY=palm.Y;move.OffsetZ=palm.Z;
            }
        }
        Paw raisedPaw;
        PointCollection restingUV,raisedUV;

        // The front coat includes a painted paw. While the arm moves, extend
        // the neighbouring underside over its footprint, reusing the same mesh.
        double pawLift;
        double PawTuck(double x,double y){
            if(x<364||x>517)return 0;
            double limit=903-.0014*(x-402)*(x-402);
            return pawLift*.72*Math.Max(0,y-limit)*Ease((x-364)/11)*Ease((517-x)/26);
        }
        void MakePawSkin(){
            restingUV=front.TextureCoordinates;
            var uv=restingUV.Clone();
            for(int i=0;i<bones.Length;i++){
                double x=bones[i].x,y=bones[i].y;
                if(x<311||x>560||y<812)continue;
                // Stretch the cloud between the feet, bending coordinates
                // over the paw silhouette before meeting the flank again.
                double a=Ease((x-311)/63)*Ease((560-x)/45)*Ease((y-812)/48);
                double tx=344+(x-374)*.16,ty=845+.53*(y-847);
                double u=x+(tx-x)*(1-Ease((x-456)/51));
                double v=ty+(840-ty)*Ease((x-420)/54);
                uv[i]=new Point((x+(u-x)*a)/1254,(y+(v-y)*a)/1254);
            }
            uv.Freeze();raisedUV=uv;
        }
        void WavePaw(double amount,double swing){
            if(red){solar.Wave(amount,swing);return;}
            // Place the palm against the original surface, then pull the
            // exposed underside up before the body's vertices are posed.
            pawLift=0;
            if(amount<.01){
                if(raisedPaw!=null&&front.TextureCoordinates==raisedUV){
                    root.Children.Remove(raisedPaw.group);
                    front.TextureCoordinates=restingUV;
                }
                return;
            }
            if(raisedPaw==null){raisedPaw=new Paw(red);MakePawSkin();}
            if(front.TextureCoordinates!=raisedUV){
                front.TextureCoordinates=raisedUV;
                root.Children.Add(raisedPaw.group);
            }
            var basePoint=FacePoint(460,846,-13);
            double dx=151-43*swing;
            double dy=154+10*Math.Cos(swing);
            var palm=FacePoint(426+amount*dx,907-amount*dy,14+amount*80);
            raisedPaw.Pose(basePoint,palm,swing,amount);
            pawLift=Ease(amount/.35);
        }
    }
}
