using System;
using System.IO;
using System.Text;

namespace NagiDesk
{
    // The injected output receives WAV bytes and never creates a SoundPlayer.
    internal static class VoicePlayerTests
    {
        static void Check(bool condition,string label)
        {
            if(!condition)throw new InvalidOperationException(label);
        }
        static void CheckWave(MemoryStream stream,byte[] pcm)
        {
            Check(stream.Position==0&&stream.Length==pcm.Length+44,"stream bounds");
            using(var read=new BinaryReader(stream,Encoding.ASCII,true)){
                Check(new string(read.ReadChars(4))=="RIFF"&&read.ReadInt32()==pcm.Length+36,"RIFF length");
                Check(new string(read.ReadChars(8))=="WAVEfmt "&&read.ReadInt32()==16,"WAVE format");
                Check(read.ReadInt16()==1&&read.ReadInt16()==1,"PCM mono");
                Check(read.ReadInt32()==24000&&read.ReadInt32()==48000,"rates");
                Check(read.ReadInt16()==2&&read.ReadInt16()==16,"bits and block size");
                Check(new string(read.ReadChars(4))=="data"&&read.ReadInt32()==pcm.Length,"payload length");
                for(int i=0;i<pcm.Length;i++)Check(read.ReadByte()==pcm[i],"PCM payload");
            }
        }
        [STAThread]
        static void Main()
        {
            byte[] pcm=new byte[960*2+2]; // 20 ms loud, 20 ms silent, one quiet sample
            for(int i=1;i<960;i+=2)pcm[i]=64;
            pcm[pcm.Length-1]=4;
            byte[] balanced=VoicePlayer.ForComparison(pcm);
            Check(balanced.Length==pcm.Length&&pcm[1]==64&&Math.Abs(BitConverter.ToInt16(balanced,0)-3282)<4,"comparison level");
            var spike=new byte[960];spike[1]=128;
            Check(BitConverter.ToInt16(VoicePlayer.ForComparison(spike),0)==-23196,"comparison peak limit");
            double level=-1;
            int starts=0,stops=0,ended=0;
            MemoryStream current=null;
            var player=new VoicePlayer(value=>{
                Check(value>=0&&value<=1,"mouth bounds");
                level=value;
            },()=>ended++,stream=>{
                Check(starts==stops,"old player stopped first");
                Check(current==null||!current.CanRead,"previous stream disposed");
                current=stream;
                CheckWave(stream,pcm);
                starts++;
                return ()=>{Check(stream.CanRead,"stream alive during stop");stops++;};
            });
            using(player){
                player.Stop();
                foreach(var invalid in new[]{null,new byte[0],new byte[1]}){
                    bool rejected=false;
                    try{player.Play(invalid);}catch(ArgumentException){rejected=true;}
                    Check(rejected&&starts==0,"invalid PCM refused");
                }
                player.Play(pcm);
                Check(level==1&&ended==0,"first frame");
                player.Advance(20);
                Check(level==0&&ended==0,"silent window");
                player.Advance(40);
                Check(level>0&&level<1&&ended==0,"partial last window");
                player.Advance(41);
                player.Advance(999);
                Check(ended==1&&level==0&&stops==1&&!current.CanRead,"automatic end exactly once");
                player.Play(pcm);
                player.Play(pcm);
                Check(stops==2&&starts==3&&ended==1&&level==1,"switch without natural end");
                player.Stop();player.Stop();
                player.Advance(999);
                Check(stops==3&&ended==1&&level==0,"manual stop");
                player.Play(pcm);
            }
            player.Dispose();player.Advance(999);
            Check(stops==4&&ended==1&&level==0&&!current.CanRead,"dispose");
            bool closed=false;
            try{player.Play(pcm);}catch(ObjectDisposedException){closed=true;}
            Check(closed&&starts==4,"no restart after dispose");
            using(var broken=new VoicePlayer(v=>{},()=>ended++,stream=>{
                current=stream;
                throw new InvalidOperationException();
            })){
                bool failed=false;
                try{broken.Play(pcm);}catch(InvalidOperationException){failed=true;}
                Check(failed&&!current.CanRead&&ended==1,"release on startup failure");
            }
            Console.WriteLine("VoicePlayerTests passed.");
        }
    }
}
