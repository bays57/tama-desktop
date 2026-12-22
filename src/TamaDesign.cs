using System;
using System.IO;
using System.Web.Script.Serialization;

namespace NagiDesk
{
    // The generator and gallery share one catalog. Each clip is decoded on demand.
    internal sealed class TamaDesign
    {
        const string StorageKey="tama-design-v1";
        sealed class Catalog {
            public string Sample { get; set; }
            public TamaDesign[] Designs { get; set; }
        }
        internal static readonly TamaDesign[] All;
        internal static readonly string Sample;
        public string Id { get; set; }
        public string Name { get; set; }
        public string Blend { get; set; }
        public string Description { get; set; }

        static TamaDesign()
        {
            using(var reader=new StreamReader(typeof(TamaDesign).Assembly.GetManifestResourceStream("TamaVoices.json"))){
                var catalog=new JavaScriptSerializer().Deserialize<Catalog>(reader.ReadToEnd());
                All=catalog.Designs;
                Sample=catalog.Sample;
                if(All==null||All.Length!=16||String.IsNullOrWhiteSpace(Sample))throw new InvalidDataException("Voice catalog");
                for(int i=0;i<All.Length;i++)
                    if(All[i].Id!=((char)('A'+i)).ToString())throw new InvalidDataException("Voice ID");
            }
        }

        internal static TamaDesign Load(string key=StorageKey)
        {
            try{
                string value=Notebook.LoadPrivate(key);
                return Array.Find(All,item=>item.Id==value);
            }catch(Exception){return null;}
        }
        internal void Save(string key=StorageKey){Notebook.SavePrivate(key,Id);}

        // tools/tama_voices.py writes canonical 44-byte RIFF headers, without metadata.
        internal byte[] ReadSample()
        {
            using(var stream=typeof(TamaDesign).Assembly.GetManifestResourceStream("TamaVoice."+Id+".wav")){
                if(stream==null||stream.Length<44+48000||stream.Length>44+48000*12)
                    throw new InvalidOperationException("Missing or invalid sample "+Id);
                using(var input=new BinaryReader(stream)){
                    if(input.ReadUInt32()!=0x46464952 || input.ReadUInt32()!=stream.Length-8 ||
                       input.ReadUInt32()!=0x45564157 || input.ReadUInt32()!=0x20746d66 ||
                       input.ReadUInt32()!=16 || input.ReadUInt16()!=1 || input.ReadUInt16()!=1 ||
                       input.ReadUInt32()!=24000 || input.ReadUInt32()!=48000 ||
                       input.ReadUInt16()!=2 || input.ReadUInt16()!=16 || input.ReadUInt32()!=0x61746164)
                        throw new InvalidOperationException("Invalid sample format "+Id);
                    int size=input.ReadInt32();
                    if(size!=stream.Length-44||size%2!=0)throw new InvalidOperationException("Invalid length "+Id);
                    return input.ReadBytes(size);
                }
            }
        }
    }
}
