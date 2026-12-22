using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Threading;
using System.Text;

namespace NagiDesk
{
    // Manual GPU integration check, separate from build -Test. No microphone or speakers.
    internal static class CottonProbe
    {
        static string[] lines={"ねえ、今日は一緒に何を作ろっか。","この宝箱、開けたら逃げ出したりして。","うん。僕、ここで待ってるね。","僕はたま。今日はのんびりしようよ。"};
        [STAThread]
        static int Main(string[] args){
            if(args.Length!=1||!CottonSettings.Available)return 2;
            var folder=Directory.CreateDirectory(args[0]);
            var loop=new DispatcherFrame();
            bool ok=false;
            using(var worker=new CottonWorker()){
                int index=-1;
                var clock=Stopwatch.StartNew();
                Action<string> fail=message=>{Console.WriteLine("FAIL: "+message);loop.Continue=false;};
                Action next=null;
                next=delegate{
                    if(index==lines.Length){ok=true;loop.Continue=false;return;}
                    var data=new MemoryStream();var id=index;
                    clock.Restart();
                    worker.Speak(id<0?"この声は途中で止めるんだ。":lines[id],pcm=>{
                        if(index!=id){fail("late chunk");return;}
                        if(data.Length==0)Console.WriteLine("line "+id+", first PCM at "+clock.ElapsedMilliseconds+" ms.");
                        if(id<0){worker.Cancel();index++;next();return;}
                        data.Write(pcm,0,pcm.Length);
                    },delegate{
                        if(index!=id||id<0||data.Length<24000){fail("invalid stream");return;}
                        Console.WriteLine("duration "+(data.Length/48)+" ms, stream ended at "+clock.ElapsedMilliseconds+" ms");
                        var path=Path.Combine(folder.FullName,"K"+(id+1)+".wav");
                        using(var writer=new BinaryWriter(File.Create(path))){
                            writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write((int)data.Length+36);
                            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);
                            writer.Write(24000);writer.Write(48000);writer.Write((short)2);writer.Write((short)16);
                            writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write((int)data.Length);writer.Write(data.ToArray());
                        }
                        index++;next();
                    },fail);
                };
                worker.Prepare();next();Dispatcher.PushFrame(loop);
            }
            return ok?0:1;
        }
    }
}
