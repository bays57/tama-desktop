using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace NagiDesk
{
    // No input or output device is opened in these checks.
    internal static class PcmTests
    {
        static void Assert(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
        }
        static void Main()
        {
            Type pcm=typeof(PcmAudio);
            Type header=pcm.GetNestedType("Header",BindingFlags.NonPublic);
            Assert(IntPtr.Size==8&&Marshal.SizeOf(header)==48,"WAVEHDR x64");
            Assert(Marshal.OffsetOf(header,"Recorded").ToInt32()==12,"input byte count");
            Assert(Marshal.OffsetOf(header,"Flags").ToInt32()==24,"driver ownership flags");
            Assert(Marshal.SizeOf(pcm.GetNestedType("Format",BindingFlags.NonPublic))==18,"WAVEFORMATEX");
            Assert(Marshal.SizeOf(pcm.GetNestedType("Clock",BindingFlags.NonPublic))==12,"MMTIME");

            var q=new PcmAudio.Fifo();
            byte[] block=new byte[960];
            q.Append(new byte[]{12});
            Assert(q.Read(block)==0&&q.Count==1,"incomplete sample preserved");
            q.Append(new byte[]{34,56,78,90});
            Assert(q.Read(block)==4&&block[0]==12&&block[3]==78&&q.Count==1,"split sample reassembled");
            q.Clear();
            int added=0,taken=0;
            var random=new Random(381);
            for(int i=0;i<500;i++){
                var chunk=new byte[random.Next(1,8000)];
                for(int j=0;j<chunk.Length;j++)chunk[j]=(byte)(added++%251);
                q.Append(chunk);
                while(q.Count>1100 || (i==499&&q.Count>1)){
                    int len=q.Read(block);
                    Assert(len>0&&len<=960&&(len&1)==0,"frame length");
                    for(int j=0;j<len;j++)Assert(block[j]==(byte)(taken++%251),"sample order across wrap");
                }
                Assert(q.Count==added-taken,"queue accounting");
            }
            q.Clear();
            q.Append(new byte[240000]);
            bool overflow=false;
            try{q.Append(new byte[2]);}catch(InvalidOperationException){overflow=true;}
            Assert(overflow&&q.Count==240000,"bounded latency");
            q.Clear();Assert(q.Read(block)==0,"interrupt releases queued audio");

            Assert(PcmAudio.ClockBytes(1,100,0,16000)==4800,"time in ms");
            Assert(PcmAudio.ClockBytes(2,2400,0,16000)==4800,"time in samples");
            Assert(PcmAudio.ClockBytes(4,4800,0,16000)==4800,"time in bytes");
            Assert(PcmAudio.ClockBytes(4,0,960,16000)==960,"completed buffers are a lower bound");
            Assert(PcmAudio.ClockBytes(1,uint.MaxValue,0,16000)==16000,"position clipped to submitted audio");
            Assert(PcmAudio.ClockBytes(8,1234,960,16000)==960,"unexpected clock format");
            Assert(PcmAudio.Energy(new byte[960],960)==0,"silent voice");
            Assert(PcmAudio.Energy(new byte[]{255,255,1,0},4)==0,"signed little-endian");
            double quiet=PcmAudio.Energy(new byte[]{0,4},2);
            Assert(quiet>0&&quiet<1&&PcmAudio.Energy(new byte[]{0,128},2)==1,"mouth amplitude range");

            int callbacks=0;
            var device=new PcmAudio(delegate{callbacks++;},delegate{callbacks++;});
            Assert(!device.Playing&&device.Mouth==0&&device.Interrupt()==0,"inert before Start");
            device.Dispose();device.Dispose();device.Play(block);
            Assert(callbacks==0&&!device.Playing&&device.Mouth==0,"disposed sessions stay inert");
            Console.WriteLine("PASS: PCM frame boundaries, queue limits, ABI, playback position and mouth (no devices)");
        }
    }
}
