using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace NagiDesk
{
    // Mono PCM16, 24 kHz, full duplex. WinMM signals an event, never a managed
    // delegate. All driver-owned memory is stable until reset + unprepare.
    internal sealed class PcmAudio : IDisposable
    {
        const int PerMs=48, CaptureBytes=40*PerMs, RenderBytes=20*PerMs;
        const uint Mapper=0xffffffff, EventCallback=0x50000;
        const string InputError="マイクを開けません。既定の入力とマイクの使用許可を確認してください。";
        const string OutputError="再生できません。既定の出力デバイスを確認してください。";
        readonly object gate=new object();
        readonly Action<byte[]> input;
        readonly Action<string> error;
        readonly Block[] capture=new Block[8], render=new Block[6];
        readonly Fifo queue=new Fifo();
        readonly byte[] scratch=new byte[RenderBytes];
        readonly Stopwatch lastFrame=new Stopwatch();
        ManualResetEvent wake;
        IntPtr mic, speaker;
        volatile bool closed;
        bool started;
        int nextIn, head, busy;
        long completed, submitted, origin;

        public PcmAudio(Action<byte[]> input, Action<string> error)
        {
            if(input==null||error==null)throw new ArgumentNullException();
            this.input=input;this.error=error;
        }
        public void Start(bool captureOnly=false)
        {
            lock(gate){
                if(closed)throw new ObjectDisposedException("PcmAudio");
                if(started)return;
                try{
                    wake=new ManualResetEvent(false);
                    var signal=wake.SafeWaitHandle.DangerousGetHandle();
                    var format=new Format{Tag=1,Channels=1,Rate=24000,BytesPerSecond=48000,Align=2,Bits=16};
                    if(!captureOnly){
                        Check(waveOutOpen(out speaker,Mapper,ref format,signal,IntPtr.Zero,EventCallback),false);
                        for(int i=0;i<render.Length;i++){
                            var b=render[i]=new Block(RenderBytes);
                            Check(waveOutPrepareHeader(speaker,b.Address,HeaderSize),false);
                            b.Prepared=true;
                        }
                    }
                    Check(waveInOpen(out mic,Mapper,ref format,signal,IntPtr.Zero,EventCallback),true);
                    for(int i=0;i<capture.Length;i++){
                        var b=capture[i]=new Block(CaptureBytes);
                        Check(waveInPrepareHeader(mic,b.Address,HeaderSize),true);
                        b.Prepared=true;
                        Check(waveInAddBuffer(mic,b.Address,HeaderSize),true);
                    }
                    Check(waveInStart(mic),true);
                    lastFrame.Restart();
                    var thread=new Thread(Pump){IsBackground=true,Name="Tama PCM"};
                    thread.Start();started=true;
                }catch{
                    CloseDevices();
                    if(wake!=null)wake.Dispose();
                    throw;
                }
            }
        }

        public bool Playing{get{lock(gate)return !closed&&(busy>0||queue.Count>1);}}
        public double Mouth
        {
            get{
                lock(gate){
                    if(closed||busy==0)return 0;
                    long position=Position();
                    for(int i=0;i<busy;i++){
                        Block b=render[(head+i)%render.Length];
                        if(position<b.End)return b.Level;
                    }
                    return 0;
                }
            }
        }
        public void BeginResponse(){lock(gate)origin=submitted+queue.Count;}
        public void Play(byte[] pcm)
        {
            if(pcm==null||pcm.Length==0)return;
            lock(gate){
                if(closed)return;
                if(!started||speaker==IntPtr.Zero)throw new InvalidOperationException(OutputError);
                queue.Append(pcm);
                wake.Set();
            }
        }
        public int Interrupt()
        {
            lock(gate){
                if(closed||!started||speaker==IntPtr.Zero)return 0;
                int ms=(int)(Math.Max(0,Position()-origin)/PerMs);
                Check(waveOutReset(speaker),false);
                queue.Clear();head=busy=0;origin=completed=submitted=0;
                return ms;
            }
        }
        long Position()
        {
            var position=new Clock{Unit=4};
            if(waveOutGetPosition(speaker,ref position,12)!=0)return completed;
            return ClockBytes(position.Unit,position.Value,completed,submitted);
        }
        internal static long ClockBytes(uint unit,uint value,long floor,long ceiling)
        {
            long bytes=unit==4?(long)value:unit==2?2L*value:unit==1?PerMs*(long)value:floor;
            return Math.Max(floor,Math.Min(ceiling,bytes));
        }
        static void Check(uint code,bool recording)
        {
            if(code!=0)throw new InvalidOperationException(recording?InputError:OutputError);
        }

        void Pump()
        {
            try{
                while(true){
                    wake.WaitOne(50);wake.Reset();
                    while(true){
                        byte[] packet;
                        lock(gate){
                            if(closed)return;
                            FlushPlayback();
                            var b=capture[nextIn];
                            if(!b.Done){
                                if(lastFrame.ElapsedMilliseconds>5000)throw new InvalidOperationException(InputError);
                                break;
                            }
                            int count=Marshal.ReadInt32(b.Address,IntPtr.Size+4);
                            if(count<=0||count>CaptureBytes||(count&1)!=0)throw new InvalidOperationException(InputError);
                            packet=new byte[count];
                            Marshal.Copy(b.Data,packet,0,count);
                            Marshal.WriteInt32(b.Address,IntPtr.Size+4,0);
                            Check(waveInAddBuffer(mic,b.Address,HeaderSize),true);
                            nextIn=(nextIn+1)%capture.Length;
                            lastFrame.Restart();
                        }
                        // The consumer may cancel this session from inside its callback.
                        if(closed)return;
                        input(packet);
                    }
                }
            }catch(Exception ex){
                lock(gate){
                    if(closed)return;
                    CloseDevices();
                }
                try{error(ex.Message==OutputError?OutputError:InputError);}catch{}
            }finally{wake.Dispose();}
        }
        void FlushPlayback()
        {
            while(busy>0&&render[head].Done){
                completed=render[head].End;
                head=(head+1)%render.Length;busy--;
            }
            while(busy<render.Length&&queue.Count>=2){
                var b=render[(head+busy)%render.Length];
                int length=queue.Read(scratch);
                Marshal.Copy(scratch,0,b.Data,length);
                Marshal.WriteInt32(b.Address,IntPtr.Size,length);
                b.Level=Energy(scratch,length);
                Check(waveOutWrite(speaker,b.Address,HeaderSize),false);
                submitted+=length;b.End=submitted;busy++;
            }
        }
        internal static double Energy(byte[] bytes,int length)
        {
            if(length<2)return 0;
            double sum=0;
            for(int i=0;i+1<length;i+=2){
                double x=unchecked((short)(bytes[i]|bytes[i+1]<<8));
                sum+=x*x;
            }
            double rms=Math.Sqrt(sum/(length/2));
            return Math.Min(1,Math.Sqrt(Math.Max(0,rms-80)/5800));
        }
        public void Dispose()
        {
            lock(gate){
                if(closed)return;
                CloseDevices();
                if(wake!=null)wake.Set();
            }
        }
        void CloseDevices()
        {
            closed=true;queue.Clear();
            if(mic!=IntPtr.Zero){
                waveInReset(mic);
                foreach(var b in capture)if(b!=null)b.Unprepare(mic,true);
                bool released=waveInClose(mic)==0;
                foreach(var b in capture)if(b!=null)b.Free(released);
                mic=IntPtr.Zero;
            }
            if(speaker!=IntPtr.Zero){
                waveOutReset(speaker);
                foreach(var b in render)if(b!=null)b.Unprepare(speaker,false);
                bool released=waveOutClose(speaker)==0;
                foreach(var b in render)if(b!=null)b.Free(released);
                speaker=IntPtr.Zero;
            }
        }

        // Bound the backlog and carry a split little-endian sample across messages.
        internal sealed class Fifo
        {
            readonly byte[] data=new byte[5000*PerMs];
            int at;
            public int Count{get;private set;}
            public void Clear(){at=Count=0;}
            public void Append(byte[] pcm)
            {
                if(pcm.Length>data.Length-Count)
                    throw new InvalidOperationException("再生が追いつきません。接続と音声出力を確認してください。");
                int tail=(at+Count)%data.Length, first=Math.Min(pcm.Length,data.Length-tail);
                Buffer.BlockCopy(pcm,0,data,tail,first);
                Buffer.BlockCopy(pcm,first,data,0,pcm.Length-first);
                Count+=pcm.Length;
            }
            public int Read(byte[] dest)
            {
                int n=Math.Min(dest.Length,Count)&~1, first=Math.Min(n,data.Length-at);
                Buffer.BlockCopy(data,at,dest,0,first);
                Buffer.BlockCopy(data,0,dest,first,n-first);
                at=(at+n)%data.Length;Count-=n;
                return n;
            }
        }

        sealed class Block
        {
            internal readonly IntPtr Address, Data;
            internal bool Prepared;
            internal long End;
            internal double Level;
            internal bool Done{get{return (Marshal.ReadInt32(Address,FlagsOffset)&1)!=0;}}
            internal Block(int size)
            {
                Address=Marshal.AllocHGlobal(HeaderSize+size);
                Data=IntPtr.Add(Address,HeaderSize);
                Marshal.StructureToPtr(new Header{Data=Data,Length=size},Address,false);
            }
            internal void Unprepare(IntPtr device,bool recording)
            {
                if(Prepared){
                    uint status=recording?waveInUnprepareHeader(device,Address,HeaderSize):
                        waveOutUnprepareHeader(device,Address,HeaderSize);
                    if(status==0)Prepared=false;
                }
            }
            internal void Free(bool deviceClosed)
            {
                // If both unprepare and close failed, the driver could still own this memory.
                if(deviceClosed||!Prepared)Marshal.FreeHGlobal(Address);
            }
        }
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct Format{internal ushort Tag,Channels;internal int Rate,BytesPerSecond;internal ushort Align,Bits,Extra;}
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            internal IntPtr Data;
            internal int Length,Recorded;
            internal IntPtr User;
            internal uint Flags,Loops;
            internal IntPtr Next,Reserved;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Clock{internal uint Unit,Value,Extra;}
        static readonly int HeaderSize=Marshal.SizeOf(typeof(Header));
        static readonly int FlagsOffset=Marshal.OffsetOf(typeof(Header),"Flags").ToInt32();
        const string Lib="winmm.dll";
        [DllImport(Lib)]static extern uint waveInOpen(out IntPtr h,uint dev,ref Format f,IntPtr signal,IntPtr instance,uint flags);
        [DllImport(Lib)]static extern uint waveInPrepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(Lib)]static extern uint waveInAddBuffer(IntPtr h,IntPtr p,int n);
        [DllImport(Lib)]static extern uint waveInStart(IntPtr h);
        [DllImport(Lib)]static extern uint waveInReset(IntPtr h);
        [DllImport(Lib)]static extern uint waveInUnprepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(Lib)]static extern uint waveInClose(IntPtr h);
        [DllImport(Lib)]static extern uint waveOutOpen(out IntPtr h,uint dev,ref Format f,IntPtr signal,IntPtr instance,uint flags);
        [DllImport(Lib)]static extern uint waveOutPrepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(Lib)]static extern uint waveOutWrite(IntPtr h,IntPtr p,int n);
        [DllImport(Lib)]static extern uint waveOutGetPosition(IntPtr h,ref Clock c,int size);
        [DllImport(Lib)]static extern uint waveOutReset(IntPtr h);
        [DllImport(Lib)]static extern uint waveOutUnprepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(Lib)]static extern uint waveOutClose(IntPtr h);
    }
}
