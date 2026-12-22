using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace NagiDesk
{
    // Fake driver only. The test never opens the system audio mapper.
    internal static class CottonPlayerTests
    {
        static void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException("CottonPlayer: "+label);
        }
        sealed class Sink : CottonPlayer.IOutput
        {
            readonly Queue<int> pending=new Queue<int>();
            readonly bool[] inUse=new bool[8];
            internal readonly MemoryStream bytes=new MemoryStream();
            internal int Count{get{return pending.Count;}}
            internal int closes;
            internal bool paused,failWrite;
            internal long at;
            public void Write(int slot,byte[] chunk,int n)
            {
                if(failWrite)throw new IOException("private diagnostic");
                Check(!inUse[slot]&&closes==0,"driver still owns block");
                Check(n>=2&&n<=960&&n%2==0,"sample boundaries");
                bytes.Write(chunk,0,n);
                pending.Enqueue(slot);inUse[slot]=true;
            }
            public bool Done(int slot){return !inUse[slot];}
            internal void Return(int n){while(n-->0)inUse[pending.Dequeue()]=false;}
            public void Pause(){paused=true;}
            public void Resume(){paused=false;}
            public long Position(long completed,long submitted){return Math.Max(completed,Math.Min(submitted,at));}
            public void Dispose(){closes++;pending.Clear();}
        }

        sealed class Run : IDisposable
        {
            internal readonly Sink sink=new Sink();
            internal readonly CottonPlayer player;
            internal int opens,starts,finishes,errors;
            internal string reason;
            internal Run()
            {
                player=new CottonPlayer(()=>{
                    Check(sink.paused&&sink.Count>0,"speaker gate before playback");
                    starts++;
                },()=>{
                    Check(sink.Count==0,"no queued audio at finish");
                    finishes++;
                },text=>{errors++;reason=text;},()=>{opens++;return sink;});
            }
            public void Dispose(){player.Dispose();}
        }

        static void Stream()
        {
            using(var run=new Run()){
                var p=run.player;var sink=run.sink;
                Check(p.Mouth==-1&&run.opens==0,"lazy output");
                p.Push(new byte[]{0});
                Check(run.starts==0&&run.opens==0,"split sample");
                byte[] source=new byte[960*2];
                for(int i=0;i<960;i+=2)source[i]=64;
                p.Push(source);
                Check(run.starts==1&&!sink.paused&&p.Mouth==1,"active first frame");
                sink.at=960;
                Check(p.Mouth==0,"second frame quiet");
                sink.Return(2);p.Poll();
                Check(run.finishes==0&&p.Mouth==0,"temporary underrun");
                p.Push(new byte[]{32});p.End();p.End();
                Check(sink.Count==1&&sink.bytes.Length==1922&&sink.bytes.ToArray()[1921]==32,
                    "final split sample preserved");
                sink.at=long.MaxValue;p.Poll();
                Check(run.finishes==0&&sink.closes==0,"reported clock cannot end playback early");
                sink.Return(1);p.Poll();p.End();p.Poll();p.Push(source);p.Dispose();
                Check(run.starts==1&&run.finishes==1&&run.errors==0&&sink.closes==1&&p.Mouth==-1,"one completion");
            }
        }
        static void PauseAndDrain()
        {
            using(var run=new Run()){
                var p=run.player;var sink=run.sink;
                p.Pause();p.Resume();p.Pause();
                var expected=new byte[960*163+14];
                var random=new Random(185);
                random.NextBytes(expected);
                int i=0;
                while(i<expected.Length){
                    int n=Math.Min(expected.Length-i,random.Next(1,8400));
                    var buffer=new byte[n];
                    Buffer.BlockCopy(expected,i,buffer,0,n);
                    p.Push(buffer);Array.Clear(buffer,0,n);i+=n;
                }
                p.End();
                Check(p.Mouth==0&&run.opens==0&&run.starts==0&&run.finishes==0,"paused before data");
                p.Resume();p.Resume();
                Check(run.starts==1&&sink.Count==8&&!sink.paused,"first resume");
                p.Pause();p.Pause();
                sink.Return(3);p.Poll();
                Check(sink.paused&&sink.Count==5&&run.finishes==0&&p.Mouth==0,"held audio");
                p.Resume();
                for(int step=0;step<200&&sink.Count>0;step++){
                    sink.Return(Math.Min(3,sink.Count));p.Poll();
                }
                byte[] actual=sink.bytes.ToArray();
                Check(actual.Length==expected.Length&&run.starts==1&&run.finishes==1&&run.errors==0,"complete drain");
                for(int j=0;j<actual.Length;j++)Check(actual[j]==expected[j],"PCM order or reuse");
            }
            using(var run=new Run()){
                run.player.Push(new byte[960]);run.player.Pause();run.player.End();
                run.sink.Return(1);run.player.Poll();
                Check(run.finishes==1,"last driver block can return while paused");
            }
        }
        static void Cancellation()
        {
            using(var run=new Run()){
                var p=run.player;
                p.Push(new byte[32000]);p.Pause();p.End();p.Dispose();p.Dispose();
                p.Resume();p.Poll();p.Push(new byte[42]);p.End();
                Check(run.sink.closes==1&&run.opens==1&&run.finishes==0&&run.errors==0&&p.Mouth==-1,"stop while paused");
            }
            using(var run=new Run()){
                run.player.Push(new byte[0]);run.player.End();run.player.End();
                Check(run.opens==0&&run.starts==0&&run.finishes==1,"empty utterance");
            }
            using(var run=new Run()){
                run.player.Push(new byte[]{1});run.player.End();
                Check(run.errors==1&&run.finishes==0&&run.opens==0,"malformed final sample");
            }
            using(var run=new Run()){
                run.sink.failWrite=true;
                run.player.Push(new byte[960]);run.player.Push(new byte[960]);run.player.End();
                Check(run.errors==1&&run.sink.closes==1&&run.finishes==0&&run.starts==0
                    &&!run.reason.Contains("private diagnostic"),"sanitized driver failure");
            }
            using(var run=new Run()){
                run.player.Pause();run.player.Push(new byte[60*48000+2]);
                Check(run.errors==1&&run.opens==0,"bounded backlog");
            }
            CottonPlayer cancel=null;var output=new Sink();
            cancel=new CottonPlayer(()=>cancel.Dispose(),()=>{throw new Exception("unexpected finish");},
                text=>{throw new Exception(text);},()=>output);
            cancel.Push(new byte[960]);
            Check(output.closes==1&&output.paused&&cancel.Mouth<0,"cancel inside start callback");
        }
        static void Timer()
        {
            var loop=new DispatcherFrame();
            var limit=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
            limit.Tick+=delegate{loop.Continue=false;};
            bool finished=false;
            var sink=new Sink();
            using(var player=new CottonPlayer(delegate{},()=>{finished=true;loop.Continue=false;},
                text=>{throw new Exception(text);},()=>sink)){
                player.Push(new byte[960]);player.End();sink.Return(1);
                limit.Start();
                try{Dispatcher.PushFrame(loop);}finally{limit.Stop();}
                Check(finished&&sink.closes==1,"dispatcher drains without further input");
            }
        }
        [STAThread]
        static void Main()
        {
            var native=typeof(CottonPlayer).GetNestedType("WaveOut",BindingFlags.NonPublic);
            var header=native.GetNestedType("Header",BindingFlags.NonPublic);
            Check(IntPtr.Size==8&&Marshal.SizeOf(header)==48&&Marshal.OffsetOf(header,"Flags").ToInt32()==24,"WAVEHDR");
            Check(Marshal.SizeOf(native.GetNestedType("Format",BindingFlags.NonPublic))==18,"WAVEFORMATEX");
            Check(Marshal.SizeOf(native.GetNestedType("Clock",BindingFlags.NonPublic))==12,"MMTIME");
            Stream();PauseAndDrain();Cancellation();Timer();
            Console.WriteLine("PASS: Cotton PCM streaming, pause, cancel, final drain and lip sync (fake output).");
        }
    }
}
