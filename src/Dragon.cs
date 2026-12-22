using System;
using System.Windows;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        Surface[] eyelid,lash,glint;
        Surface smileLine;
        const int Segments=24;

        void InitDragon(){
            cx=509;cy=273;cz=147;
            eyelid=new Surface[2];lash=new Surface[2];glint=new Surface[2];
            for(int i=0;i<2;i++){
                eyelid[i]=new Surface(root,"#28424A","#685143",Segments,awake);
                for(int j=0;j<=Segments;j++){
                    double t=j/(double)Segments;
                    double u=(519+t*40)/1254,v=(218-16*t)/1254;
                    eyelid[i].Map(j,new Point(u,v),new Point(u,v+12.0/1254));
                }
                lash[i]=new Surface(root,"#291917","#160F10",Segments);
                glint[i]=new Surface(root,"#A58862","#77593F",Segments);
            }
            smileLine=new Surface(root,"#38251F","#523927",Segments);
        }
        Bone DragonBone(double x,double y,double z){
            var b=new Bone{x=x,y=y,z=z};
            b.head=Ease((478-y)/174);
            double left=Ease((Math.Min(403,405-(y-472)*.075)-x)/66);
            double right=Ease((x-589-Math.Max(0,y-610)*.74)/126);
            b.wing=(right-left)*Ease((y-288)/110);
            b.head*=1-Math.Abs(b.wing);
            b.tail=Ease((y-1054+Math.Max(0,Math.Min(142,x-765))*.88)/66)
                *Ease((1001-x)/90)*(.28+.72*Ease((886-x)/490));
            b.breath=Weight(x,y,482,508,204,300);
            b.cheek=Weight(x,y,489,237,51,28);
            b.brow=Weight(x,y,481,179,73,34);
            b.lid=(205-y)*Weight(x,y,487,205,42,22)+(179-y)*Weight(x,y,377,179,20,27);
            b.lip=Ease((y-267+.10*(x-400))/12)*Weight(x,y,392,276,90,56);
            b.paws=Weight(x,y,498,1030,74,54)+Weight(x,y,368,1033,66,59);
            return b;
        }
        Point3D DragonPose(ref Bone b,double x,double y,double z){
            double side=b.wing<0?-1:1;
            double lever=Math.Max(0,(b.x-(side<0?402:619))*side);
            double sweep=wings*b.wing,angle=Math.Abs(b.wing)*wings;
            // Shoulder fold, dihedral and bend towards the trailing edge.
            z+=lever*angle;
            x-=.5*side*lever*angle*angle;
            y-=lever*angle*.39;
            x+=sweep*(b.y-566)*.11;
            y+=tail*b.tail*.67;
            x-=tail*b.tail*(b.y-1100)*.0018;
            z+=b.tail*tail*.88;
            y-=breath*b.breath*1.05+joy*(b.cheek*6+b.paws*15);
            z+=breath*b.breath*1.81;
            y-=curious*b.brow*8;
            y+=b.lid*(.30*joy+.11*curious);
            y+=open*b.lip*22;
            z-=open*b.lip*3;
            return new Point3D(x-627,627-y,z);
        }
        void Eye(int i,double amount){
            if(amount<.009){eyelid[i].Clear();lash[i].Clear();glint[i].Clear();return;}
            for(int j=0;j<=Segments;j++){
                double t=j/(double)Segments;
                double h=Math.Pow(Math.Max(0,Math.Sin(Math.PI*t)),.72);
                double x,y,upper,lower;
                if(i==0){
                    x=451+t*71;
                    y=214-15*t+4*t*t;
                    upper=y-23*h;lower=y+15*h;
                }else{
                    x=371+t*18;y=170+23*t;
                    upper=y-20*h;lower=y+17*h;
                }
                double mid=lower-(6+joy*14)*h;
                double end=upper+(mid-upper)*amount;
                double bottom=upper+(lower-upper)*amount;
                double stroke=3.5*h*amount;
                eyelid[i].Set(j,FacePoint(x,upper,3),FacePoint(x,bottom,3));
                lash[i].Set(j,FacePoint(x,end-stroke,6),FacePoint(x,end+stroke*.45,6));
                glint[i].Set(j,FacePoint(x,end+stroke*.45,6),FacePoint(x,end+stroke*.94,6));
            }
            eyelid[i].Flush();lash[i].Flush();glint[i].Flush();
        }
        void DragonExpression(){
            // Upper and lower lids meet along an arc. Smiling lifts the
            // outer corner. The jaw rotates independently of head tracking.
            Eye(0,close);Eye(1,close);
            if(open<.011&&joy<.012){lips.Clear();tongue.Clear();smileLine.Clear();return;}
            for(int j=0;j<=Segments;j++){
                double t=j/(double)Segments,h=Math.Sin(Math.PI*t);
                double x=355+123*t;
                double y=266+2.9*Math.Sin(4*t)-14*t*t-joy*7*t*t;
                double gap=22*open*h*(1.24-.62*t);
                var top=FacePoint(x,y,7);
                var bottom=top+new Vector3D(0,-gap,0);
                lips.Set(j,top,bottom);
                var front=new Vector3D(0,0,2);
                tongue.Set(j,bottom+front+new Vector3D(0,gap*.4*h,0),bottom+front);
                smileLine.Set(j,top+front+new Vector3D(0,h*1.9,0),top+front-new Vector3D(0,h*1.8,0));
            }
            lips.Flush();tongue.Flush();smileLine.Flush();
        }
    }
}
