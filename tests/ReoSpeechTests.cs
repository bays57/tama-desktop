using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    internal static class ReoSpeechTests
    {
        internal static void Check(bool ok,string label){if(!ok)throw new Exception("Reo: "+label);}
        internal sealed class Stub : ICottonWorker
        {
            internal int Prepares,Released;
            public void Prepare(){Prepares++;}
            public void Dispose(){Released++;}
            public void Cancel(){}
            public void Speak(string s,Action<byte[]> chunk,Action end,Action<string> fail){throw new NotImplementedException();}
        }

        [STAThread] static int Main(string[] args)
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Chat host=null;
            try{
                byte[] pcm=ReoSpeech.Design.ReadSample();
                Check(pcm.Length>3*48000&&pcm.Length<=10*48000,"reference duration");
                var samples=new short[pcm.Length/2];Buffer.BlockCopy(pcm,0,samples,0,pcm.Length);
                Check(samples.Max(n=>Math.Abs((int)n))<29200&&samples.Average(n=>(double)n*n)>1000000,"level and headroom");
                Check(!TamaDesign.All.Any(item=>item.ReadSample().SequenceEqual(pcm)),"own voice");
                Check(Encoding.UTF8.GetString(ReoSpeech.WorkerSource()).Contains("--reo"),"bundled worker");
                Check(ReoSpeech.Key(true)!=ReoSpeech.Key(false)&&ReoSpeech.Key(true).StartsWith("reo-")&&
                    ReoSpeech.Key(false).StartsWith("reo-"),"preferences separated");
                var escaped=ReoSpeech.WindowsLine("A & <voice> B");
                Check(escaped.Contains("pitch=")&&escaped.Contains("rate=")&&escaped.Contains("A &amp; &lt;voice&gt; B"),"safe Windows speech");
                Check(!VoiceStyle.All.Contains(VoiceStyle.Reo)&&VoiceStyle.Reo.MakeFx()!=null&&
                    VoiceStyle.Reo.Perform("俺").Contains("少年")&&!VoiceStyle.Plain.Perform("僕").Contains("少年"),"private direct style");
                var worker=new Stub();
                var voice=new Voice(app.Dispatcher,()=>true,()=>worker,null);
                host=new Chat(delegate{},voice,"test-reo-"+Guid.NewGuid().ToString("N"));
                host.CheckReoSpeech(worker,args.Length==1?args[0]:null);
                Console.WriteLine("PASS: Reo sample, settings, local preview, worker isolation and native fallback.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(host!=null)host.Finish();app.Shutdown();}
        }
    }
    internal sealed partial class Chat
    {
        internal void CheckReoSpeech(ReoSpeechTests.Stub worker,string preview){
            var original=chosenStyle;
            PrepareSpeech();
            SetAppearance(Look.Dragon);
            ReoSpeechTests.Check(worker.Released==0&&worker.Prepares==1,"same speaker keeps a warm engine");
            SetAppearance(Look.Reo);
            ReoSpeechTests.Check(worker.Released==1&&chosenStyle==original,"release Tama");
            PrepareSpeech();
            if(preview!=null)new VoiceDialog(this,true).ShowSettings(preview);
            new VoiceDialog(this,ReoSpeech.Design).CheckReoPreview();
            SetAppearance(Look.Cloud);
            ReoSpeechTests.Check(worker.Released==2&&worker.Prepares==2&&chosenStyle==original,"release Reo");
        }
        sealed partial class VoiceDialog
        {
            int played,stopped;
            internal VoiceDialog(Chat owner,TamaDesign expected):this(owner,true){
                player.Dispose();
                player=new VoicePlayer(value=>host.previewMouth=value,StopPreview,stream=>{
                    ReoSpeechTests.Check(stream.Length==expected.ReadSample().Length+44,"full preview");
                    played++;return ()=>{stopped++;};
                });
            }
            internal void CheckReoPreview(){
                ShowVoiceTab(true);
                ReoSpeechTests.Check(reo&&account==null&&directPicker==null&&reoListen!=null,"no shared settings");
                reoListen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ReoSpeechTests.Check(played==1&&audibleDesign==ReoSpeech.Design&&host.previewMouth>=0,"Reo preview");
                Close();
                ReoSpeechTests.Check(stopped==1&&host.previewMouth<0,"preview closes");
            }
        }
    }
}
