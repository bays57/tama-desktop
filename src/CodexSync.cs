using System;
using System.Diagnostics;

namespace NagiDesk
{
    // Only the desktop player's volume is observed. No audio, transcripts or
    // account data are exchanged. Render on WPF's clock, never on the COM thread.
    internal sealed class CodexSync : IDisposable
    {
        const string Manner =
            "可愛い相棒でゲーム作り仲間。気持ちに寄り添い、相談には自分の意見と理由をはっきり伝える。"+
            "日本語で短く気軽に。ときどき真顔で冗談を言う。毎回質問で締めず、ゲームではプレイヤー目線で話す。"+
            "作業は頼まれたときだけ。まず一言で挨拶して。";
        internal const string Prompt =
            "この会話では、星雲の子「たま」として話して。一人称は「僕」。ふわふわした雲の精霊で、"+Manner;
        const string DragonPrompt =
            "この会話では「たま」として話して。一人称は「僕」。今の姿は「青晶の竜」。青緑の鱗に金色の瞳と角、紫水晶色の翼。"+
            "胸元にはしずく形の水晶の首飾り。姿の話は会話に合うときだけ。僕らは"+Manner;
        public static string PromptFor(Look look){return look==Look.Reo?ReoVoice.CodexPrompt:look==Look.Dragon?DragonPrompt:Prompt;}
        public static string DraftUriFor(Look look){return "codex://new?prompt="+Uri.EscapeDataString(PromptFor(look));}
        public static string DraftUri {get{return DraftUriFor(Look.Cloud);}}
        public static bool OpenDraft(){return OpenDraft(Look.Cloud);}
        public static bool OpenDraft(Look look){
            try{
                using(var p=Process.Start(new ProcessStartInfo(DraftUriFor(look)){UseShellExecute=true})){}
                return true;
            }catch(System.ComponentModel.Win32Exception){return false;}
            catch(InvalidOperationException){return false;}
            catch(System.Security.SecurityException){return false;}
        }

        readonly Stopwatch clock=new Stopwatch();
        CodexMeter meter;
        double demoEnd;
        public readonly Performance Pose=new Performance();
        public bool Enabled{get{return meter!=null;}}
        public bool Previewing{get{return demoEnd>0;}}
        public bool Active{get{return Enabled||Previewing;}}
        public bool Connected{get{return meter!=null&&meter.Connected;}}
        public string Status{get{return Previewing?"動作テスト　·　音声なし":Enabled?meter.Status:"Codex の通話に口の動きを合わせます";}}
        public bool Start(){
            if(Enabled){demoEnd=0;return true;}
            Dispose();
            try{meter=new CodexMeter();meter.Start();clock.Restart();return true;}
            catch{Dispose();return false;}
        }
        public void Preview(){
            if(!clock.IsRunning)clock.Start();
            demoEnd=clock.Elapsed.TotalSeconds+4.4;
            Pose.Reset();
        }
        public void Tick(){
            double t=clock.Elapsed.TotalSeconds;
            if(Previewing){
                double elapsed=t-demoEnd+4.4;
                if(t<demoEnd){
                    double value=TestLevel(elapsed);
                    Pose.Next(t,value>.02,value);return;
                }
                demoEnd=0;Pose.Reset();
                if(!Enabled)clock.Reset();
            }
            if(Enabled)Pose.Next(t,meter.Speaking,meter.Level);
        }
        internal static double TestLevel(double t){
            if(t<.28||t>3.35||(t>1.3&&t<1.9))return 0;
            return .12+.82*Math.Abs(Math.Sin(t*12.4)*(.8+.2*Math.Sin(t*4.6)));
        }
        public void Dispose(){
            var old=meter;meter=null;clock.Reset();demoEnd=0;Pose.Reset();
            if(old!=null)old.Dispose();
        }

        // Accent the first syllable after a pause. A short nod follows a full
        // phrase. Silence is not evidence of the user's speech or emotion.
        internal sealed class Performance
        {
            public double Mouth,Age;
            public string State="idle";
            double lastVoice=-10,begin=-10,lastFrame=-10;
            bool speaking,wasPhrase;
            public void Reset(){
                Mouth=Age=0;State="idle";lastVoice=begin=lastFrame=-10;
                speaking=wasPhrase=false;
            }
            public void Next(double time,bool active,double level){
                double dt=Math.Max(.001,Math.Min(.2,time-lastFrame));lastFrame=time;
                level=Double.IsNaN(level)||Double.IsInfinity(level)?0:Math.Max(0,Math.Min(1,level));
                if(active){
                    if(!speaking&&time-lastVoice>.42){begin=time;wasPhrase=false;}
                    lastVoice=time;
                    if(time-begin>.56)wasPhrase=true;
                    speaking=true;
                }else if(time-lastVoice>.14)speaking=false;
                double target=active?level:0;
                Mouth+=(target-Mouth)*(1-Math.Exp(-dt*(target>Mouth?54:26)));
                if(Mouth<.013)Mouth=0;
                double gap=time-lastVoice;
                if(speaking){State="voicing";Age=Math.Max(0,time-begin);}
                else if(wasPhrase&&gap<1.14){State="settling";Age=Math.Max(0,gap-.14);}
                else if(gap<6){State="listen";Age=gap;}
                else{State="idle";Age=0;}
            }
        }
    }
}
