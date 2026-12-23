using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    // One conversation with two characters: who said what in the stored lines, on the screen and in each request.
    // No network, microphone or stored API key.
    internal static class SharedTalkTests
    {
        internal sealed class Quiet : IVoice
        {
            internal string Spoken;
            internal Action Done;
            public double Mouth {get{return -1;}}
            public void ListenAuto(Action<string> recognized,Action<string> error){}
            public void Listen(Action<string> recognized,Action<string> error){}
            public void Speak(string text,Action finished,Action<string> error){Spoken=text;Done=finished;}
            public void Stop(){Done=null;}
            public void Dispose(){}
        }
        internal static void Check(bool ok,string name){if(!ok)throw new InvalidOperationException("Shared talk: "+name);}

        [STAThread]
        static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string id="test-shared-"+Guid.NewGuid().ToString("N");
            app.Dispatcher.BeginInvoke(new Action(async delegate{
                int code=1;Chat chat=null;
                try{
                    Lines();
                    var voice=new Quiet();
                    chat=new Chat(delegate{},voice,id);
                    await chat.TestSharedTalk(voice);
                    Console.WriteLine("PASS: speakers in stored lines, on the screen, in text files, in requests and across calls.");
                    code=0;
                }catch(Exception e){Console.Error.WriteLine(e);}
                finally{
                    if(chat!=null)chat.Finish();
                    Notebook.SavePrivate(id,"");
                    app.Shutdown(code);
                }
            }));
            return app.Run();
        }

        static void Lines()
        {
            string[] old={"おはよう","おはよう。","坂で宝箱が転がる","いいね。"};
            foreach(var look in new[]{Look.Cloud,Look.Dragon})
                Check(look.Recall(old).SequenceEqual(old)&&look.Company(old)==""&&look.Sign("うん")=="うん","older conversations stay as they are");
            var talk=new List<string>(old);
            talk.Add("正直どう？");talk.Add(Look.Reo.Sign("つまらない。"));
            talk.Add(GameShot.Marker+" 12:34:56");talk.Add(Look.Reo.Sign("右の壁を使え。"));
            talk.Add(GameShot.Marker+" 12:35:56");talk.Add(Look.Dragon.Sign("橋の下も気になるな。"));
            Check(String.Join(",",talk.Select((line,i)=>Look.Speaker(talk,i)))=="自分,たま,自分,たま,自分,れお,,れお,,たま","speakers");
            Check(Look.Words(talk,3)=="いいね。"&&Look.Words(talk,5)=="つまらない。"&&Look.Words(talk,6)=="［れおの自動提案］ 12:34:56"&&
                Look.Words(talk,8)=="［たまの自動提案］ 12:35:56","words without a mark");
            Check(Look.Speaker(talk.GetRange(0,7),6)==""&&Look.Words(talk.GetRange(0,7),6).StartsWith(GameShot.Marker),"a heading that waits for its line");

            var tama=Look.Cloud.Recall(talk);var reo=Look.Reo.Recall(talk);
            Check(tama[1]=="おはよう。"&&tama[5]=="［れおの返事］つまらない。"&&tama[7]=="［れおの返事］右の壁を使え。"&&tama[9]=="橋の下も気になるな。","for Tama");
            Check(reo[1]=="［たまの返事］おはよう。"&&reo[5]=="つまらない。"&&reo[6]=="［れおの自動提案］ 12:34:56"&&reo[9]=="［たまの返事］橋の下も気になるな。","for Reo");
            Check(tama.Length==talk.Count&&reo.Length==talk.Count&&reo[4]=="正直どう？"&&talk[5]!="つまらない。","a copy with the same turns");
            Check(Look.Cloud.Company(talk).Contains("［れおの返事］")&&Look.Reo.Company(talk).Contains("［たまの返事］")&&
                Look.Reo.Company(new string[0])==""&&Look.Reo.Company(new[]{"やあ",Look.Reo.Sign("おう。")})=="","the label is explained");
            for(int i=0;i<6;i++){talk.Add("続き"+i);talk.Add("うん。");}
            Check(Look.Cloud.Company(talk)==""&&Look.Reo.Company(talk)!="","only while it is sent");
            Check(Look.Cloud.Heading==GameShot.Marker&&Look.Reo.Heading=="［れおの自動提案］"&&
                GameShot.Instructions(false,true,0).Contains(GameShot.Marker),"heading of a suggestion");
        }
    }

    internal sealed partial class Chat
    {
        static void Check(bool ok,string name){SharedTalkTests.Check(ok,name);}
        // Captions in brackets, and an arrow in front of the user's own lines.
        string Shown()
        {
            return String.Join("|",lines.Children.OfType<FrameworkElement>().Select(part=>{
                var label=part as TextBlock;
                if(label!=null)return "("+label.Text+")";
                var bubble=part as Border;
                return bubble==null?"":(bubble.HorizontalAlignment==HorizontalAlignment.Right?">":"")+((TextBox)bubble.Child).Text;
            }));
        }
        async Task Ask(string text)
        {
            entry.Text=text;Submit();
            var clock=Stopwatch.StartNew();
            while(pending!=null){
                if(clock.ElapsedMilliseconds>4000)throw new TimeoutException(text);
                await Task.Delay(15);
            }
        }
        void InCall(Action talk)
        {
            ++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");
            talk();Pause();
            Check(!inCall&&History.Count%2==0,"hang up");
        }

        internal async Task TestSharedTalk(SharedTalkTests.Quiet audio)
        {
            ProviderId=0;
            Check(Shown().StartsWith("おかえり。雲の上"),"greeting of Tama");
            Check(ApplyLook(Look.Reo)&&Shown().StartsWith(Look.Reo.Greeting)&&History.Count==0,"greeting of Reo");
            SetMode(1);Check(Shown().StartsWith(Look.Reo.AtWork),"and at work");SetMode(0);
            ApplyLook(Look.Cloud);

            await Ask("うなずいて");
            string tama=History[1];
            Check(ApplyLook(Look.Reo)&&Shown()==">うなずいて|(たま)|"+tama,"an earlier reply gets its name");
            await Ask("うなずいて");
            string reo=Look.Words(History,3);
            Check(History[3]!=reo&&Look.Speaker(History,3)=="れお"&&reo!=tama&&Shown()==">うなずいて|(たま)|"+tama+"|>うなずいて|(れお)|"+reo,"names where the speaker changes");
            await Ask("うなずいて");
            Check(Look.Words(History,5)!=reo&&Shown().EndsWith("|(れお)|"+reo+"|>うなずいて|"+Look.Words(History,5)),"no name twice in a row, no line twice either");
            Check(Transcript(0)=="自分　うなずいて"&&Transcript(1)=="たま　"+tama&&Transcript(3)=="れお　"+reo,"text file and notes");
            Check(ApplyLook(Look.Dragon)&&Shown()==">うなずいて|"+tama+"|>うなずいて|(れお)|"+reo+"|>うなずいて|"+Look.Words(History,5),"seen by Tama");

            // What a connection receives.
            foreach(var look in Look.All){
                Check(ApplyLook(look),"next speaker");
                string other=look==Look.Reo?"［たまの返事］"+tama:"［れおの返事］"+reo;
                var past=look.Recall(History);
                var direct=DirectPrompt(Role,Mode,past,"",look);
                foreach(string request in new[]{CodexChat.Compose(Role,Mode,past,"どう思う？",null,null,"",look.Who),Realtime.Session(Role,Mode,past,"",false),
                    direct.Instructions+"\n"+String.Join("\n",direct.Items.Select(item=>item.role+" "+item.text))})
                    Check(request.Contains(other)&&!request.Contains("［れお］")&&request.Contains("口調は合わせない")&&request.Contains(look.Who),"told apart: "+look.Id);
            }
            Check(Body==Look.Reo&&CodexChat.Compose(Role,Mode,new string[0],"やあ",null,null,"",Body.Who).StartsWith("これは会話専用のデスクトップアプリです。日本語で「れお」自身の返事"),"Codex answers as Reo");

            // Calls. Nobody continues a reply by the other one.
            History.Clear();ApplyLook(Look.Cloud);
            InCall(delegate{
                LiveEvent("assistant","もしもし。");LiveEvent("assistant","聞こえる？");LiveEvent("output","雲の");
                Check(entry.Text=="たま　雲の","caption of Tama");LiveEvent("assistant","上だよ。");
            });
            Check(String.Join("|",History)=="（通話開始）|もしもし。\n聞こえる？\n上だよ。","a call with Tama");
            ApplyLook(Look.Reo);
            InCall(delegate{
                LiveEvent("assistant","おう。");LiveEvent("assistant","で、何だ？");LiveEvent("output","俺は");
                Check(entry.Text=="れお　俺は","caption of Reo");LiveEvent("assistant","俺だ。");
                LiveEvent("user","宝箱の話");LiveEvent("assistant","聞くぞ。");
            });
            Check(History.Count==6&&History[2]=="（通話開始）"&&Look.Speaker(History,3)=="れお"&&Look.Words(History,3)=="おう。\nで、何だ？\n俺だ。"&&
                Look.Words(History,5)=="聞くぞ。"&&Look.Words(History,1)=="もしもし。\n聞こえる？\n上だよ。","a call with Reo");
            Check(Shown().Contains("|(れお)|おう。"),"shown with the name");

            // The answer to a spoken line, and a reply that is lost on the way.
            ++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");
            LocalEvent("text","一回転");
            var clock=Stopwatch.StartNew();
            while(audio.Done==null&&clock.ElapsedMilliseconds<4000)await Task.Delay(15);
            Check(audio.Spoken!=null&&!audio.Spoken.Contains("［")&&entry.Text=="れお　"+audio.Spoken,"spoken without a mark");
            for(int i=0;i<8&&audio.Done!=null;i++){var done=audio.Done;audio.Done=null;done();}
            Check(Look.Speaker(History,History.Count-1)=="れお"&&!ApplyLook(Look.Cloud)&&Body==Look.Reo,"stored, and no other speaker during a call");
            LocalEvent("text","れお、ストップ。");
            Check(!inCall&&History.Count==8,"hang up by name");
            LiveIntro();Check(Shown().Contains(Look.Reo.OnPhone),"introduction of a voice-only connection");
        }
    }
}
