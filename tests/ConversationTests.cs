// Compile alongside src/*.cs and the usual resources with /main:NagiDesk.ConversationTests.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;

namespace NagiDesk
{
    internal static class ConversationTests
    {
        internal sealed class FakeVoice : IVoice
        {
            public double Mouth { get { return -1; } }
            internal int Automatic, Manual, Spoken;
            internal string Last;
            internal Action<string> Heard, Failed;
            internal Action Finished;
            public void ListenAuto(Action<string> recognized, Action<string> error)
            {
                Automatic++; Heard=recognized; Failed=error;
            }
            public void Listen(Action<string> recognized, Action<string> error)
            {
                Manual++; Heard=recognized; Failed=error;
            }
            public void Speak(string text, Action finished, Action<string> error)
            {
                Spoken++; Last=text; Finished=finished; Failed=error;
            }
            public void Stop() { Heard=Failed=null; Finished=null; }
            public void Dispose() { Stop(); }
        }

        [STAThread]
        static int Main()
        {
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            // Run the real async continuations on a dispatcher without showing a window.
            app.Dispatcher.BeginInvoke(new Action(async delegate {
                int code=1;
                Chat chat=null;
                try {
                    var audio=new FakeVoice();
                    string mood=null;
                    chat=new Chat(s=>mood=s,audio,"test-conversation-"+Guid.NewGuid().ToString("N"));
                    await chat.ExerciseConversation(audio,()=>mood);
                    Console.WriteLine("PASS: offline conversation, gestures, history and voice cancellation");
                    code=0;
                } catch(Exception ex) {
                    Console.Error.WriteLine(ex);
                } finally {
                    if(chat!=null)chat.Finish();
                    app.Shutdown(code);
                }
            }));
            return app.Run();
        }
    }

    internal sealed partial class Chat
    {
        static void CheckConversation(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
        }
        static async Task WaitForConversation(Func<bool> done,string name)
        {
            var clock=Stopwatch.StartNew();
            while(!done()){
                if(clock.ElapsedMilliseconds>4000)throw new TimeoutException(name);
                await Task.Delay(15);
            }
        }

        internal async Task ExerciseConversation(ConversationTests.FakeVoice audio,Func<string> mood)
        {
            ProviderId=0;
            aloud=false;
            CheckConversation(DemoMode && !IsVisible && History.Count==0,"offline, hidden, fresh");
            CheckConversation(Title=="たまと話す" && placeholder.Text.Contains("たま"),"hiragana display name");
            entry.Text="うなずいて";
            Submit();
            await WaitForConversation(()=>pending==null,"first reply");
            CheckConversation(History.Count==2 && History[0]=="うなずいて" && History[1].Length>0 &&
                mood()=="nod" && audio.Spoken==0,"demo text and gesture");
            CheckConversation(Gesture("敵が飛んでくる")==null && Gesture("たま、一回転して！")=="spin" && Gesture("タマ、一回転して！")=="spin",
                "commands versus descriptions");
            CheckConversation(Gesture("ねえ、たまちゃん、うなずいて")=="nod" && Gesture("たまに飛んでくる")==null &&
                Gesture("おやすみ、たま")=="sleep","Tama address and ordinary adverb");
            CheckConversation(Gesture("れお、一回転して！")=="spin" && Gesture("ねえ、レオくん、うなずいて")=="nod" &&
                Gesture("LEOちょっと手を振って")=="wave" && Gesture("おやすみ、れお")=="sleep" && Gesture("いつもありがとう、玲央")=="happy" &&
                Gesture("れお、かっこいい！")=="happy" && Gesture("れおが飛んで落ちる")==null,"the other name");
            foreach(string name in new[]{"たま","れお","レオ","Leo"})
                CheckConversation(EndPhrase.IsMatch(name+"、ストップ。") && Hold.IsMatch(name+"、ちょっと待って"),"called by name in a call: "+name);

            entry.Text="下書き";
            SetMode(1);
            CheckConversation(History.Count==0 && entry.Text=="","separate game thread");
            entry.Text="坂で宝箱が転がる";
            Submit();
            await WaitForConversation(()=>pending==null,"game reply");
            CheckConversation(History.Count==2 && History[1].Length>0,"game history");
            SetMode(0);
            CheckConversation(History.Count==2 && History[0]=="うなずいて" && entry.Text=="下書き","restore daily draft and history");
            ToggleListen();
            CheckConversation(listening && audio.Manual==1 && audio.Automatic==0,"one-shot dictation");
            audio.Heard("を確認");
            CheckConversation(!listening && !entry.IsReadOnly && entry.Text=="下書きを確認" &&
                pending==null && History.Count==2,"review without sending");
            entry.Clear();

            // Enter after the confirmation dialog, never opening the real microphone.
            StartConversation();
            CheckConversation(handsFree && listening && audio.Automatic==1 && entry.IsReadOnly,"start hands-free");
            audio.Heard("一回転");
            await WaitForConversation(()=>playing && pending==null,"hands-free reply");
            CheckConversation(audio.Spoken==1 && History.Count==4 && History[2]=="一回転" &&
                audio.Last==History[3] && mood()=="speak","one spoken reply");
            audio.Finished();
            CheckConversation(mood()=="spin" && !listening,"gesture before next turn");
            await WaitForConversation(()=>listening && audio.Automatic==2,"resume once");
            audio.Heard("たま、ストップ。");
            CheckConversation(!handsFree && !listening && !playing && History.Count==4 &&
                pending==null && audio.Spoken==1,"stop phrase is not submitted");

            StartConversation();
            var stale=audio.Heard;
            stale("こんにちは");
            CheckConversation(pending!=null,"reply in flight");
            SendOrStop();
            stale("遅れた認識結果");
            await Task.Delay(400);
            CheckConversation(!handsFree && pending==null && audio.Spoken==1 && History.Count==4 &&
                entry.Text!="遅れた認識結果","cancel pending and ignore late recognition");
            entry.Clear();

            StartConversation();
            audio.Heard("おはよう");
            await WaitForConversation(()=>playing && pending==null,"second spoken reply");
            var finish=audio.Finished;
            int calls=audio.Automatic;
            finish();
            Pause();
            finish();
            await Task.Delay(700);
            CheckConversation(!listening && !playing && !handsFree && audio.Automatic==calls &&
                audio.Heard==null && provider.IsEnabled && !entry.IsReadOnly,"no ghost reactivation after pause");
            StartConversation();
            audio.Failed("聞き取れませんでした。");
            CheckConversation(!handsFree && !listening && History.Count==6,
                "recognition failure stops without sending");
            CheckConversation(audio.Spoken==3 && playing && News!=null,"and is announced away from the window");
            audio.Finished();
            CheckConversation(!playing && mood()=="idle","quiet after the notice");

            foreach(string offer in new[]{"おやつあげる","おやつをあげる","おやつ上げる","おやつどうぞ",
                                         "たま、おやつだよ！","たまにおやつをあげる","はい、星形のクッキーどうぞ。"}){
                CheckConversation(Gesture(offer)=="snack"&&Gesture(offer,true)==null,"cloud only: "+offer);
            }
            foreach(string line in new[]{"おやつ","おやつは何が好き？","クッキーを食べたい","敵におやつをあげる",
                                        "おやつをあげる機能を作りたい","おやつをあげない"})
                CheckConversation(Gesture(line)==null,"food discussion: "+line);
            entry.Text="たま、おやつどうぞ！";
            Submit();
            CheckConversation(mood()=="snack"&&pending!=null,"eat before the reply");
            await WaitForConversation(()=>pending==null,"snack reply");
            CheckConversation(mood()=="idle"&&History.Count==8&&History[7].Contains("星のクッキー")
                &&audio.Spoken==3,"offline snack, release thinking state");
            CheckConversation(Demo.Reply(Mode,History.ToArray(),History[6],null,null,Look.Cloud)!=History[7],
                "varied snack response");
            CheckConversation(!Demo.Reply(Mode,null,History[6],null,null,Look.Dragon).Contains("星のクッキー"),
                "no dragon snack response");
        }
    }
}
