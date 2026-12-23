using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace NagiDesk
{
    // Coordinate convention in the rig files: X right, Y down and Z toward the viewer.
    // The front is projectively textured. Back faces are coloured by the sampled volume.
    internal sealed partial class Familiar : Grid
    {
        readonly Model3DGroup root=new Model3DGroup();
        readonly MeshGeometry3D front=new MeshGeometry3D(),back=new MeshGeometry3D();
        readonly ScaleTransform shadowScale=new ScaleTransform();
        readonly AxisAngleRotation3D spin=new AxisAngleRotation3D(new Vector3D(0,1,0),0);
        readonly ScaleTransform3D turnScale=new ScaleTransform3D();
        readonly TranslateTransform3D lift=new TranslateTransform3D();
        readonly AxisAngleRotation3D roll=new AxisAngleRotation3D(new Vector3D(0,0,1),0);
        bool mirror;
        readonly ScaleTransform viewSide=new ScaleTransform();
        int side;
        float[] depth;
        Bone[] bones;
        Point3D[] frame;
        double yaw,pitch,cant,breath,wings,tail,joy,eyeSquint,close,open,curious;
        double cx,cy,cz;
        int[] triangle;
        readonly MeshGeometry3D face=new MeshGeometry3D();
        readonly GeometryModel3D head;
        readonly Material awake,rest,smiling,thought;
        Surface lips,tongue,fang;
        static Stream Asset(string id){return Assembly.GetExecutingAssembly().GetManifestResourceStream(id);}
        // れお shares the rig of the cloud, and with it every gesture. The paint, the jewels and the face are its own.
        readonly bool dragon,red;
        static readonly System.Collections.Generic.Dictionary<string,BitmapSource> gallery=new System.Collections.Generic.Dictionary<string,BitmapSource>();
        static readonly BitmapSource[] portraits=new BitmapSource[2];
        internal static BitmapSource Portrait(Look look,bool happy=false)
        {
            if(look!=Look.Cloud)return Artwork("",look);
            int i=happy?1:0;
            if(portraits[i]!=null)return portraits[i];
            var photo=new BitmapImage();
            using(var file=Asset(happy?"Tama-Smile.png":"Tama.png")){
                photo.BeginInit();photo.StreamSource=file;photo.CacheOption=BitmapCacheOption.OnLoad;
                photo.DecodePixelWidth=256;photo.EndInit();
            }
            photo.Freeze();portraits[i]=photo;return photo;
        }
        // れお's other faces are only the part of the picture that changes, at FaceArea.
        internal static readonly Rect FaceArea=new Rect(120/1254.0,440/1254.0,520/1254.0,290/1254.0);
        internal static BitmapSource Artwork(string name,Look look)
        {
            string id=(look==Look.Dragon?"Dragon":look==Look.Reo?"Reo":"Star")+name+".png";
            BitmapSource known;
            if(gallery.TryGetValue(id,out known))return known;
            var bitmap=new BitmapImage();
            using(var file=Asset(id)){
                bitmap.BeginInit();bitmap.StreamSource=file;bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.EndInit();
            }
            bitmap.Freeze();if(name=="")gallery[id]=bitmap;return bitmap;
        }
        // Restore the orientation stored in an existing layout.
        public void Mirror(){mirror=!mirror;viewSide.ScaleX=mirror?-1:1;}
        static double Sat(double u){return Math.Min(1,Math.Max(0,u));}
        static double Ease(double u){double v=Sat(u);return v*v*(3-2*v);}
        static double Weight(double x,double y,double px,double py,double sx,double sy)
        {
            double u=(x-px)/sx,v=(y-py)/sy;
            return Math.Exp(-u*u-v*v);
        }
        struct Bone
        {
            public double x,y,z,head,wing,tail,breath,cheek,lip,brow,lid,paws;
            public double nearFoot,farFoot,rearFoot,earA,earB,eyes,feather,tailEnd,tailBend;
        }
        Bone Bind(double x,double y,double z)
        {
            if(dragon)return DragonBone(x,y,z);
            Bone b=new Bone{x=x,y=y,z=z};
            // The cheek, paws and sweeping tail have their own soft falloff.
            b.head=Ease((958-y)/186)*Ease((939-x)/290)*Ease((y-134)/234);
            b.wing=Ease((490-y)/232)*Math.Max(Ease((x-744)/182),Ease((383-x)/99));
            b.tail=Ease((y-672)/326)*Ease((x-605)/127);
            b.breath=Weight(x,y,551,647,485,310);
            b.cheek=Weight(x,y,564,651,102,78)+Weight(x,y,186,608,103,73);
            b.lip=Weight(x,y,366,646,57,29);b.brow=Weight(x,y,507,555,77,49);
            b.paws=Weight(x,y,242,869,67,69)+Weight(x,y,437,915,78,64);
            b.lid=(599-y)*Weight(x,y,499,599,59,53)+(565-y)*Weight(x,y,257,565,59,53);
            StarWeights(ref b);
            return b;
        }
        Point3D Deform(Bone b){return Deform(ref b);}
        Point3D Deform(ref Bone b)
        {
            double x=b.x,y=b.y,z=b.z;
            if(b.head>.00001){
                double dx=x-cx,dy=y-cy,dz=z-cz;
                x+=b.head*(yaw*dz-cant*dy-.5*dx*(yaw*yaw+cant*cant));
                y+=b.head*(pitch*dz+cant*dx-.5*dy*(pitch*pitch+cant*cant));
                z-=b.head*(yaw*dx+pitch*dy+.5*dz*(pitch*pitch+yaw*yaw));
            }
            if(dragon)return DragonPose(ref b,x,y,z);
            return StarPose(ref b,x,y,z);
        }
        double Z(double x,double y)
        {
            double px=Sat(x/1254)*(side-1.001),py=Sat(y/1254)*(side-1.001);
            int i=(int)px,j=(int)py,a=j*side+i;
            double u=px-i,v=py-j;
            return (1-v)*((1-u)*depth[a]+u*depth[a+1])+v*((1-u)*depth[a+side]+u*depth[a+side+1]);
        }
        Point3D FacePoint(double x,double y,double offset)
        {return Deform(Bind(x,y,Z(x,y)))+new Vector3D(0,0,offset);}
        public Familiar():this(Look.Cloud){}
        public Familiar(Look look)
        {
            dragon=look==Look.Dragon;red=look==Look.Reo;
            var camera=new OrthographicCamera(new Point3D(0,0,3000),new Vector3D(0,0,-1),new Vector3D(0,1,0),1390);
            var viewport=new Viewport3D{Camera=camera,ClipToBounds=false,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=viewSide};
            var shadow=new Ellipse{Fill=new RadialGradientBrush(Color.FromArgb(70,20,27,46),Color.FromArgb(0,20,27,46)),
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=shadowScale,IsHitTestVisible=false};
            var bg=new Grid{IsHitTestVisible=false};
            foreach(double k in new[]{.903,.094,.003})bg.RowDefinitions.Add(new RowDefinition{Height=new GridLength(k,GridUnitType.Star)});
            Grid.SetRow(shadow,1);bg.Children.Add(shadow);Children.Add(bg);
            var scene=new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(146,143,160)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(154,148,135),new Vector3D(.5,-1,-.48)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(81,104,141),new Vector3D(-.8,.31,.5)));
            var transform=new Transform3DGroup();transform.Children.Add(new RotateTransform3D(spin));
            if(!dragon)transform.Children.Add(new RotateTransform3D(tip));
            transform.Children.Add(new RotateTransform3D(roll));transform.Children.Add(turnScale);transform.Children.Add(lift);root.Transform=transform;
            scene.Children.Add(root);
            using(var reader=new BinaryReader(Asset(dragon?"Dragon.mesh":"Tama.mesh"))){
                int count=reader.ReadInt32(),nf=reader.ReadInt32(),nb=reader.ReadInt32();side=reader.ReadInt32();
                bones=new Bone[count];frame=new Point3D[count];var uv=new Point[count];var palette=new Point[count];
                for(int i=0;i<count;i++){
                    double x=reader.ReadSingle(),y=reader.ReadSingle(),z=reader.ReadSingle();
                    double r=reader.ReadSingle(),g=reader.ReadSingle(),b=reader.ReadSingle();
                    bones[i]=Bind(x,y,z);uv[i]=new Point(x/1254,y/1254);
                    palette[i]=new Point(Sat((r+g+b)/3),Sat(.50+(r-b)*1.75));
                }
                front.TextureCoordinates=new PointCollection(uv);back.TextureCoordinates=new PointCollection(palette);
                triangle=new int[nf*3];for(int k=0;k<nf*3;k++)triangle[k]=reader.ReadInt32();
                var frontIdx=new Int32Collection();var faceIdx=new Int32Collection();
                for(int i=0;i<triangle.Length;i+=3){
                    var p=bones[triangle[i]];
                    bool facial=!dragon&&p.y>452&&p.y<705&&p.x>149&&p.x<603;
                    var indexes=facial?faceIdx:frontIdx;
                    for(int j=0;j<3;j++)indexes.Add(triangle[i+j]);
                }
                front.TriangleIndices=frontIdx;face.TriangleIndices=faceIdx;face.TextureCoordinates=front.TextureCoordinates;
                var reverse=new int[nb*3];for(int k=0;k<nb*3;k++)reverse[k]=reader.ReadInt32();
                back.TriangleIndices=new Int32Collection(reverse);
                depth=new float[side*side];for(int i=0;i<depth.Length;i++)depth[i]=reader.ReadSingle();
            }
            awake=Skin("");rest=dragon?awake:Skin("Rest");smiling=dragon?awake:Skin("Joy");thought=dragon?awake:Skin("Think");
            root.Children.Add(new GeometryModel3D(front,awake));
            head=new GeometryModel3D(face,awake);
            // An empty TriangleIndices collection is an implicit triangle list in WPF.
            if(!dragon)root.Children.Add(head);
            var mat=new MaterialGroup();
            mat.Children.Add(new DiffuseMaterial(Rear()));mat.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(24,24,24)),26));mat.Freeze();
            root.Children.Add(new GeometryModel3D(back,mat));
            // Keep the head pivot inside the shallower sculpted face.
            cx=402;cy=631;cz=dragon?209:167;
            lips=new Surface(root,red?"#33090D":"#2D1720",dragon?"#48272B":red?"#6B1E1E":"#5B3232",24);
            tongue=new Surface(root,dragon?"#C78678":"#E38B8E",dragon?"#874944":"#A0525D",24);
            if(dragon)InitDragon();
            else{InitJewels();InitShine();}
            if(red)fang=new Surface(root,"#FFFFFF","#FFF1DE",2);
            viewport.Children.Add(new ModelVisual3D{Content=scene});Children.Add(viewport);
            Animate(.01,0,0,"idle",0);
        }
        Material Skin(string name)
        {
            var box=new Rect(0,0,1,1);
            var art=new DrawingGroup();
            using(var context=art.Open()){
                context.DrawRectangle(new SolidColorBrush(dragon?Color.FromRgb(62,54,56):red?Color.FromRgb(214,84,70):Color.FromRgb(244,228,228)),null,box);
                var look=dragon?Look.Dragon:red?Look.Reo:Look.Cloud;
                if(red&&name!="")context.DrawImage(Artwork("",look),box);
                context.DrawImage(Artwork(name,look),red&&name!=""?FaceArea:box);
                if(!dragon)context.DrawRectangle(new SolidColorBrush(Color.FromArgb(18,0,0,0)),null,box);
            }
            var brush=new DrawingBrush(art) {ViewportUnits=BrushMappingMode.Absolute,Viewport=box,Stretch=Stretch.Fill};
            RenderOptions.SetBitmapScalingMode(brush,BitmapScalingMode.HighQuality);brush.Freeze();
            if(dragon)return Opaque(brush);
            // WPF adds the lighting pass to the painted colour.
            var coat=new MaterialGroup();
            coat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(22,20,23))));
            coat.Children.Add(new EmissiveMaterial(brush));
            coat.Freeze();return coat;
        }
        static Material Opaque(Brush color)
        {
            var m=new MaterialGroup();
            m.Children.Add(new DiffuseMaterial(Brushes.Black));m.Children.Add(new EmissiveMaterial(color));
            m.Freeze();return m;
        }
        Brush Rear()
        {
            const int n=96;var pixels=new byte[n*n*4];
            for(int j=0;j<n;j++)for(int i=0;i<n;i++){
                double value=i/(n-1.0), hue=j/(n-1.0)-.5;int p=(j*n+i)*4;
                const double a=.3;
                double r=value+a*hue,g=value-.10*hue,b=value-a*hue+.015;
                // The rig knows only the blue cloud. For れお its light and shade become a flame.
                if(red){r=1-1.3*Math.Pow(1-value,1.6);g=.86*Math.Pow(value,3.3);b=.75*Math.Pow(value,3.2);}
                pixels[p]=(byte)(255*Sat(b));pixels[p+1]=(byte)(255*Sat(g));pixels[p+2]=(byte)(255*Sat(r));pixels[p+3]=255;
            }
            var src=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,pixels,n*4);
            return new ImageBrush(src){ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,1,1),Stretch=Stretch.Fill};
        }
        // Each control strip is placed in the local tangent plane of the reconstructed face.
        // Mouth and tongue share the head transform and move while speaking.
        sealed class Surface
        {
            readonly MeshGeometry3D mesh=new MeshGeometry3D();
            readonly Point3D[] vertices;
            public Surface(Model3DGroup parent,string top,string bottom,int n,Material skin=null)
            {
                var brush=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),(Color)ColorConverter.ConvertFromString(bottom),90);
                var material=skin??Opaque(brush);
                vertices=new Point3D[(n+1)*2];
                for(int i=0;i<=n;i++){
                    mesh.TextureCoordinates.Add(new Point(1.0*i/n,0));mesh.TextureCoordinates.Add(new Point(1.0*i/n,1));
                    int j=2*i;
                    if(i>0)foreach(int k in new[]{j-2,j-1,j,j,j-1,j+1})mesh.TriangleIndices.Add(k);
                }
                parent.Children.Add(new GeometryModel3D(mesh,material){BackMaterial=material});
            }
            public void Map(int j,Point a,Point b){
                mesh.TextureCoordinates[2*j]=a;mesh.TextureCoordinates[2*j+1]=b;
            }
            public void Set(int j,Point3D a,Point3D b){vertices[2*j]=a;vertices[2*j+1]=b;}
            public void Flush(){mesh.Positions=new Point3DCollection(vertices);}
            public void Clear(){if(mesh.Positions.Count>0)mesh.Positions=new Point3DCollection();}
        }
        // The painted smirk of れお, every 15 units from x=340.
        static readonly double[] Smirk={638.5,636.5,643,646.5,640.5};
        void Expression()
        {
            if(dragon){DragonExpression();return;}
            head.Material=joy>.55?smiling:close>.55?rest:curious>.42?thought:awake;
            if(open<.01){lips.Clear();tongue.Clear();if(red)fang.Clear();return;}
            for(int j=0;j<=24;j++) {
                double t=j/24.0,h=Math.Sin(Math.PI*t);
                double x=336+52*t;
                double y=633+.10*(x-362)+7*Math.Sin(Math.Abs(x-362)*.073);
                double gap=open*h*(31-8*Math.Sin(Math.Abs(x-362)*.073));
                if(red){
                    int k=Math.Min(3,j/6);double v=j/6.0-k;
                    x=340+60*t;y=Smirk[k]+v*(Smirk[k+1]-Smirk[k]);gap=open*h*29;
                }
                lips.Set(j,FacePoint(x,y-2*h,13),FacePoint(x,y+gap,14));
                double w=Sat((h-.33)*1.25);
                tongue.Set(j,FacePoint(x,y+gap-w*open*16,16),FacePoint(x,y+gap,16));
            }
            lips.Flush();tongue.Flush();
            if(!red)return;
            for(int j=0;j<=2;j++)fang.Set(j,FacePoint(386+6*j,646-j,18),FacePoint(391.5+j*.5,j==1?646+15*Sat(open*3):646-j,18));
            fang.Flush();
        }
        public void Animate(double t,double dx,double dy,string mood,double age)
        {
            Animate(t,dx,dy,mood,age,-1);
        }
        public void Animate(double t,double dx,double dy,string mood,double age,double mouth)
        {
            bool sleep=mood=="sleep",say=mood=="speak",listen=mood=="listen";
            double a=Math.Sin(t*2.1),b=Math.Sin(t*1.52),f=Ease(Math.Min(age,2.58-age)*2.5);
            double flying=mood=="fly"?f:0,nod=mood=="nod"?Math.Sin(Math.PI*2.1*age)*Ease(Math.Min(age,1.62-age)*3):0;
            double smile=mood=="happy"?Ease(Math.Min(age,3.71-age)*2.8):0;
            double attentive=listen?1:0;
            curious=mood=="think"?1:mood=="thinkpose"?Ease(Math.Min(age,3.73-age)*2.1):0;
            joy=smile;
            double sleepy=sleep?Ease(age*1.95):0;
            double blink=Math.Min(Math.Abs(t%5.07-2.71),Math.Abs(t%8.31-6.23));
            close=Math.Max(sleepy,Math.Max(smile,1-Ease((blink-.069)*8.4)));
            eyeSquint=curious*.04;
            open=mouth>=0?Sat(mouth):(say?.05+.91*Math.Abs(Math.Sin(age*10.6)):0);
            breath=6*a+3*b;
            yaw=(mirror?-dx:dx)*.085*(1-sleepy)+.019*b;
            pitch=dy*.063*(1-sleepy)+.016*a+.118*nod+.132*sleepy-.064*smile+curious*.03;
            cant=.023*b-.079*attentive-.223*curious+.108*sleepy-.102*smile;
            wings= .074*Math.Sin(t*2.49)+flying*.31*Math.Sin(age*11.1)+smile*.082*Math.Sin(t*7.2);
            tail=19*Math.Sin(t*1.95)+26*smile*Math.Sin(age*6);
            lift.OffsetY=10*a+flying*(45+10*b)-sleepy*14+smile*(21+17*Math.Sin(age*7.6));
            roll.Angle=.89*b+smile*1.15*Math.Sin(age*5.5);
            // A tiny head beat and wing lift follow the voice, independent of
            // character dialogue. Do not infer a happy/sad face from volume.
            if(mood=="voicing"){
                double beat=Ease(age*4.8)*(.42+.58*open);
                pitch+=beat*(.038*Math.Sin(age*5.2)-.038);
                cant+=.062*beat*Math.Cos(age*2.1);
                lift.OffsetY+=8*beat;
                wings+=.053*beat;
                tail+=10*beat*Math.Sin(t*4.1);
                roll.Angle+=.92*beat*Math.Cos(age*2);
            }else if(mood=="settling"){
                double pulse=Math.Sin(age*Math.PI);
                pitch+=.115*pulse*pulse;
                cant-=.075*age;
                wings+=.032*pulse;
            }
            // A banked barrel roll keeps the expression in sight through the turn.
            double turn=mood=="spin"?Ease(age/1.8):0;
            double bank=Math.Sin(turn*Math.PI);
            if(dragon){
                yaw*=.82;cant*=.69;pitch*=1.05;
                wings*=1.10;
                lift.OffsetY*=.58;
                lift.OffsetY+=flying*14;
            }
            spin.Angle=1.6*b-3.9*curious+(mirror?-dx:dx)*2.8*(1-sleepy)+14*Math.Sin(turn*2*Math.PI);
            if(dragon)spin.Angle*=.66;
            roll.Angle+=360*turn;
            turnScale.ScaleX=turnScale.ScaleY=turnScale.ScaleZ=1-.165*bank;
            lift.OffsetY+=bank*18;
            shadowScale.ScaleY=.85;
            if(!dragon)StarPerformance(t,dx,dy,mood,age,sleepy,flying);
            shadowScale.ScaleX=.62-.002*lift.OffsetY;
            for(int i=0;i<bones.Length;i++)frame[i]=Deform(ref bones[i]);
            var points=new Point3DCollection(frame);points.Freeze();front.Positions=points;if(!dragon)face.Positions=points;back.Positions=points;
            if(!dragon)PoseJewels();
            Expression();
        }
    }
}
