using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    internal sealed partial class Familiar
    {
        // The Blender export uses the same rest coordinates as the body.
        // Keep the triangle topology and weights fixed while the pose changes.
        sealed class JewelGroup
        {
            internal readonly Bone[] Anchors;
            internal readonly Point3D[] Points;
            internal readonly MeshGeometry3D Mesh=new MeshGeometry3D();
            internal readonly GeometryModel3D Model;

            internal JewelGroup(int count,Material material)
            {
                Anchors=new Bone[count];
                Points=new Point3D[count];
                Model=new GeometryModel3D(Mesh,material){BackMaterial=material};
            }
        }
        JewelGroup[] jewels;

        static SolidColorBrush Tint(Color color,double amount)
        {
            return new SolidColorBrush(Color.FromRgb((byte)(color.R*amount),
                (byte)(color.G*amount),(byte)(color.B*amount)));
        }

        Material JewelMaterial(Color color,byte kind)
        {
            // Sapphire and amethyst become ruby and garnet.
            if(red&&kind==1)color=Color.FromRgb(color.B,(byte)(color.R/2),(byte)(color.G*.4));
            // Gold picks up a broad warm reflection. Cut stones catch a
            // narrower cool highlight, and tiny stars stay bright in shadow.
            double glow=kind==0?.43:kind==1?.53:.87;
            double diffuse=kind==0?.68:kind==1?.57:.18;
            Color glint=kind==0?Color.FromRgb(117,89,52):
                kind==1?red?Color.FromRgb(150,112,92):Color.FromRgb(104,118,141):Color.FromRgb(60,53,45);
            var material=new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(Tint(color,diffuse)));
            material.Children.Add(new EmissiveMaterial(Tint(color,glow)));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(glint),kind==1?58:32));
            material.Freeze();
            return material;
        }

        void InitJewels()
        {
            using(var reader=new BinaryReader(Asset("Tama.trim"))){
                int groups=reader.ReadInt32();
                if(groups<1||groups>4096)throw new InvalidDataException("Tama.trim groups");
                jewels=new JewelGroup[groups];
                for(int i=0;i<groups;i++){
                    var color=Color.FromRgb(reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
                    byte kind=reader.ReadByte();
                    int count=reader.ReadInt32(),faces=reader.ReadInt32();
                    if(kind>2||count<3||faces<1||12L*count+12L*faces>reader.BaseStream.Length-reader.BaseStream.Position)
                        throw new InvalidDataException("Tama.trim header");
                    var group=new JewelGroup(count,JewelMaterial(color,kind));
                    for(int j=0;j<count;j++){
                        double x=reader.ReadSingle(),y=reader.ReadSingle(),z=reader.ReadSingle();
                        if(Double.IsNaN(x+y+z)||Double.IsInfinity(x+y+z))
                            throw new InvalidDataException("Tama.trim vertex");
                        group.Anchors[j]=Bind(x,y,z);
                    }
                    var indices=new Int32Collection(checked(faces*3));
                    var corners=new int[3];
                    for(int j=0;j<faces;j++){
                        bool crest=true;
                        for(int k=0;k<3;k++){
                            int index=corners[k]=reader.ReadInt32();
                            if(index<0||index>=count)throw new InvalidDataException("Tama.trim index");
                            crest&=IsCrest(ref group.Anchors[index]);
                        }
                        // The crescent on the forehead is たま's. れお has a painted sun there.
                        if(!red||!crest)foreach(int k in corners)indices.Add(k);
                    }
                    indices.Freeze();
                    group.Mesh.TriangleIndices=indices;
                    jewels[i]=group;
                    root.Children.Add(group.Model);
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length)
                    throw new InvalidDataException("Tama.trim trailing data");
            }
        }

        static bool IsCrest(ref Bone b){return b.x>350&&b.x<500&&b.y>360&&b.y<510;}
        double pendant;
        static bool IsPendant(ref Bone b){return b.x>688&&b.x<762&&b.y>430&&b.y<572&&b.z>160;}
        void PoseJewels()
        {
            foreach(var group in jewels){
                for(int j=0;j<group.Anchors.Length;j++){
                    Point3D p=Deform(ref group.Anchors[j]);
                    if(IsPendant(ref group.Anchors[j])){
                        double arm=group.Anchors[j].y-430;
                        p+=new Vector3D(arm,group.Anchors[j].x-713,-.45*arm)*pendant;
                    }
                    group.Points[j]=p;
                }
                var positions=new Point3DCollection(group.Points);
                positions.Freeze();
                group.Mesh.Positions=positions;
            }
        }
    }
}
