using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace NagiDesk
{
    internal static class GameWatchTests
    {
        internal sealed class Audio : IVoice
        {
            public double Mouth {get{return 0;}}
            public string Spoken;
            public Action Done;
            public void Listen(Action<string> ok,Action<string> fail){throw new Exception("unexpected mic");}
            public void ListenAuto(Action<string> ok,Action<string> fail){throw new Exception("unexpected mic");}
            public void Speak(string text,Action done,Action<string> error){Spoken=text;Done=done;}
            public void Stop(){Done=null;}
            public void Dispose(){Stop();}
        }

        internal sealed class Game
        {
            public long Ms;
            public bool Front=true,Valid=true,Blank;
            public int Reads,Calls;
            public GameShot Last;
            public CancellationToken Token;
            public string Response="敵の予告を明るくしてみよう。";
            public TaskCompletionSource<string> Pending;
            public Color Color=Color.Blue;
            public ManualResetEventSlim Gate;
            GameFrame Read()
            {
                Interlocked.Increment(ref Reads);
                if(Gate!=null&&!Gate.Wait(4000))throw new TimeoutException("blocked fixture");
                if(Blank)throw new GameWindow.BlankFrameException();
                using(var bitmap=new Bitmap(200,120)){
                    using(var g=Graphics.FromImage(bitmap))g.Clear(Color);
                    return GameFrame.FromBitmap(bitmap,new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc).AddMilliseconds(Ms));
                }
            }
            public GameWatch Select(int seconds=30,bool coach=false)
            {
                return new GameWatch("test-game",coach,seconds,()=>Valid,()=>Front,Read,delegate(GameShot shot,CancellationToken token){
                    Calls++;Last=shot;Token=token;
                    return Pending==null?Task.FromResult(Response):Pending.Task;
                },()=>Ms);
            }
        }

        [STAThread] static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Dispatcher.BeginInvoke(new Action(async delegate{
                int code=1;Chat chat=null;
                string id="test-watch-"+Guid.NewGuid().ToString("N");
                try{
                    var audio=new Audio();
                    chat=new Chat(delegate{},audio,id){
                        ShowInTaskbar=false,ShowActivated=false,Topmost=false,Opacity=0
                    };
                    chat.Show();
                    await chat.TestWatching(audio);
                    Console.WriteLine("PASS: game watch, image questions, proactive feedback, rate limits, voice, cancellation and privacy");
                    code=0;
                }catch(Exception ex){Console.Error.WriteLine(ex);}
                finally{if(chat!=null)chat.Finish();Notebook.SavePrivate(id,"");app.Shutdown(code);}
            }));
            return app.Run();
        }
    }

    internal sealed partial class Chat
    {
        static void VerifyWatch(bool condition,string label)
        {
            if(!condition)throw new Exception("GameWatch: "+label);
        }

        static async Task UntilWatch(Func<bool> predicate)
        {
            var timer=Stopwatch.StartNew();
            while(!predicate()){
                if(timer.ElapsedMilliseconds>4000)throw new TimeoutException("game watch");
                await Task.Delay(10);
            }
        }

        void SelectTestGame(GameWatch game)
        {
            StartWatching(game);
            VerifyWatch(watchTimer.IsEnabled,"scheduled");
            watchTimer.Stop(); // Drive the same ticks with a virtual clock.
        }

        internal async Task TestWatching(GameWatchTests.Audio audio)
        {
            ProviderId=0;SetMode(1);ToggleSharing();
            VerifyWatch(watch==null&&status.Text.Contains("Codex"),"offline has no capture");
            // No stored API key is loaded, and no real request, capture or mic is started.
            initializing=true;ProviderId=1;initializing=false;SetMode(1);
            key.Password="local-fixture";
            var game=new GameWatchTests.Game{Front=false};
            SelectTestGame(game.Select());
            VerifyWatch(!CanAttach&&!CanLink&&!key.IsEnabled&&shareGame.IsEnabled,"sharing controls");
            await WatchTick();
            VerifyWatch(game.Reads==0&&game.Calls==0,"no automatic background capture");
            game.Front=true;await WatchTick();
            VerifyWatch(game.Reads==1&&game.Calls==0,"local baseline");
            game.Ms=4000;game.Color=Color.Green;await WatchTick();
            VerifyWatch(game.Calls==1&&game.Last.Hint.Contains("上は約4秒前")&&game.Last.Hint.Contains("ゲーム自体")&&
                game.Last.Picture.Name=="gameplay.jpg"&&game.Last.Picture.Data.Length>100,"ordered pair and developer focus");
            VerifyWatch(History.Count==2&&History[0].StartsWith(GameShot.Marker)&&History[1]==game.Response&&
                !History[0].Contains("test-game")&&audio.Done==null,"separate tip, no private title");
            game.Ms+=5000;game.Color=Color.Red;await WatchTick();
            VerifyWatch(game.Calls==1,"cooldown");
            game.Ms+=30000;game.Color=Color.Green;await WatchTick();
            VerifyWatch(game.Calls==1,"static");
            game.Ms+=5000;game.Color=Color.Blue;game.Response="[PASS]";await WatchTick();
            VerifyWatch(game.Calls==2&&History.Count==2,"no forced comment");
            game.Ms+=31000;game.Blank=true;await WatchTick();await WatchTick();
            VerifyWatch(game.Calls==2&&watch!=null&&!watch.SampleDue,"skip fade");
            game.Blank=false;game.Ms+=5000;game.Color=Color.Red;
            game.Pending=new TaskCompletionSource<string>();
            var auto=WatchTick();
            await UntilWatch(()=>game.Calls==3);
            entry.Text="もう少し具体的に教えて";
            VerifyWatch(game.Token.IsCancellationRequested&&suggesting==null,"typing preempts auto");
            game.Pending.SetResult("stale");await auto;game.Pending=null;
            VerifyWatch(History.Count==2&&entry.Text.Length>0,"preserve draft");
            game.Front=false;game.Response="外周だけを光らせてみよう。";
            Submit();await UntilWatch(()=>pending==null);
            VerifyWatch(game.Calls==4&&game.Last.History[1]=="敵の予告を明るくしてみよう。"&&
                game.Last.Message=="もう少し具体的に教えて"&&History.Count==4&&entry.Text=="","follow-up with screen and earlier idea");
            ToggleSharing();
            VerifyWatch(watch==null&&!watchTimer.IsEnabled&&CanAttach&&key.IsEnabled,"explicit stop");

            game=new GameWatchTests.Game();
            SelectTestGame(game.Select(0,true));
            await WatchTick();game.Ms=99999;await WatchTick();
            VerifyWatch(game.Reads==0&&game.Calls==0,"manual only");
            game.Blank=true;entry.Text="暗転";Submit();await UntilWatch(()=>pending==null);
            VerifyWatch(game.Calls==0&&entry.Text=="暗転"&&watch!=null&&shareGame.IsEnabled,"blank keeps draft");
            game.Blank=false;entry.Clear();
            Submit();await UntilWatch(()=>pending==null);
            VerifyWatch(game.Calls==1&&game.Last.Hint.Contains("プレイの改善")&&game.Last.Hint.Contains("1コマ")&&
                game.Last.Message.Contains("今の場面"),"one tap coach");
            game.Pending=new TaskCompletionSource<string>();entry.Text="保留中";
            Submit();await UntilWatch(()=>game.Calls==2);
            int before=History.Count;
            Pause();game.Pending.SetResult("late");await Task.Delay(40);
            VerifyWatch(game.Token.IsCancellationRequested&&watch==null&&entry.Text=="保留中"&&History.Count==before,"cancel manual");
            entry.Clear();

            game=new GameWatchTests.Game{Response="足場の縁に色を付けてみよう。"};
            SelectTestGame(game.Select());
            ++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");
            await WatchTick();game.Ms=5000;await WatchTick();
            VerifyWatch(current!=null&&current.Automatic&&audio.Spoken==game.Response&&History.Count==before+2,"duplex suggestion");
            LocalEvent("speech","");LocalEvent("text","じゃあ別の案は？");
            await UntilWatch(()=>game.Calls==2&&audio.Done!=null);
            VerifyWatch(game.Last.Message=="じゃあ別の案は？"&&game.Last.History.Length==before+2,"duplex interrupt without duplicate history");
            audio.Done();
            VerifyWatch(current==null&&History.Count==before+4,"duplex complete");
            game.Blank=true;game.Ms+=5000;LocalEvent("speech","");LocalEvent("text","今どう？");
            await UntilWatch(()=>playing);
            VerifyWatch(game.Calls==3&&game.Last.Picture==null&&game.Last.Hint==GameShot.Unseen,"blank is answered without a picture");
            audio.Done();
            VerifyWatch(watch!=null&&inCall&&History.Count==before+6&&CanSuggest(),"blank keeps mic");
            game.Blank=false;
            game.Ms+=31000;game.Color=Color.Green;game.Pending=new TaskCompletionSource<string>();
            auto=WatchTick();await UntilWatch(()=>game.Calls==4);
            LocalEvent("speech","");LocalEvent("text","ストップ");
            VerifyWatch(!inCall&&watch==null&&game.Token.IsCancellationRequested,"voice stop cancels auto");
            game.Pending.SetResult("late");await auto;
            VerifyWatch(audio.Done==null&&History.Count==before+6,"no late speech");
            await TestCallSharing(audio);
            await TestReoWatching(audio);
            await TestClosed(audio);
            before=History.Count-6;

            game=new GameWatchTests.Game();SelectTestGame(game.Select());
            await WatchTick();game.Ms=5000;game.Pending=new TaskCompletionSource<string>();
            auto=WatchTick();await UntilWatch(()=>game.Calls==1);
            game.Front=false;game.Pending.SetResult("別のアプリで読み上げない");await auto;
            VerifyWatch(History.Count==before+6&&watch!=null,"foreground lost during reply");
            Pause();

            game=new GameWatchTests.Game();
            SelectTestGame(game.Select());
            await WatchTick();
            for(int i=0;i<GameWatch.AutoLimit+2;i++){
                game.Ms+=31000;game.Color=i%2==0?Color.Red:Color.Blue;await WatchTick();
            }
            VerifyWatch(game.Calls==GameWatch.AutoLimit&&!watch.Automatic,"cap");
            game.Ms=1800000;await WatchTick();
            VerifyWatch(watch==null,"session timeout");
            game=new GameWatchTests.Game();SelectTestGame(game.Select());
            game.Valid=false;await WatchTick();
            VerifyWatch(watch==null&&game.Reads==0,"target lost");
            game=new GameWatchTests.Game();SelectTestGame(game.Select());
            SetMode(0);VerifyWatch(watch==null&&History.Count==0,"topic isolation");
            SetMode(1);SelectTestGame(game.Select());
            ProviderId=3;
            VerifyWatch(watch==null&&History.Count==0,"provider isolation");
            SelectTestGame(game.Select());
            using(game.Gate=new ManualResetEventSlim(false)){
                auto=WatchTick();await UntilWatch(()=>game.Reads>0);
                Hide();game.Gate.Set();await auto;
            }
            VerifyWatch(watch==null&&game.Calls==0,"hidden during capture");
        }

        // The other character suggests under its own name, and the mark in the stored line is not read out.
        async Task TestReoWatching(GameWatchTests.Audio audio)
        {
            SetMode(0);
            VerifyWatch(ApplyLook(Look.Reo)&&History.Count==0,"Reo at the screen");
            var game=new GameWatchTests.Game{Response="[happy] 右の壁を蹴れ。"};
            SelectTestGame(game.Select());
            ++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");
            await WatchTick();game.Ms=5000;game.Color=Color.Green;await WatchTick();
            VerifyWatch(audio.Spoken=="右の壁を蹴れ。"&&History.Count==2&&Look.Speaker(History,1)=="れお"&&
                Look.Words(History,0).StartsWith("［れおの自動提案］ ")&&Look.Words(History,1)==audio.Spoken,"suggestion of Reo");
            audio.Done();
            VerifyWatch(!ApplyLook(Look.Cloud),"no other speaker while sharing");
            game.Valid=false;await WatchTick();
            VerifyWatch(watch==null&&inCall&&audio.Spoken.StartsWith("画面の共有が止まったぞ。"),"Reo says that sharing has ended");
            Hide();VoiceError("音声認識が応答しません。");
            VerifyWatch(!inCall&&playing&&audio.Spoken.StartsWith("悪い、通話が切れた。"),"Reo says that the call was lost");
            audio.Done();Show();
            VerifyWatch(ApplyLook(Look.Cloud),"Tama again");
            History.Clear();SetMode(1);
        }

        async Task TestCallSharing(GameWatchTests.Audio audio)
        {
            // Everyday talk can share a screen too, without losing the conversation.
            SetMode(0);
            var game=new GameWatchTests.Game{Ms=5000};
            VerifyWatch(CanShare,"ready to share");
            listening=true;VerifyWatch(!CanShare,"not while dictating");
            ++session;inCall=handsFree=true;Controls();LocalEvent("listening","");
            VerifyWatch(shareGame.IsEnabled&&TimeUp(lastSound+90000,true)&&!TimeUp(lastSound+89000,true),"sharing can join a silent-limited call");
            SelectTestGame(game.Select());
            VerifyWatch(inCall&&shareGame.IsEnabled&&!TimeUp(lastSound+600000,true)&&TimeUp(1800000,true),"quiet players keep the call");

            LocalEvent("speech","");LocalEvent("text","これ何？");
            await UntilWatch(()=>playing);
            VerifyWatch(game.Reads==1&&game.Calls==1&&game.Last.Picture!=null&&game.Last.Hint.Contains("1コマ"),"one read for a short question");
            audio.Done();
            game.Ms+=20000;LocalEvent("speech","");await UntilWatch(()=>game.Reads==2);
            await watch.Sample();int reads=game.Reads; // The scene may change only after that read has ended.
            game.Ms+=3000;game.Color=Color.Red;LocalEvent("text","さっきの場面から、どう変わったと思う？");
            await UntilWatch(()=>playing);
            VerifyWatch(game.Reads==reads+1&&game.Last.Hint.Contains("上は約3秒前"),"longer question shows both moments");
            audio.Done();

            ToggleSharing();
            VerifyWatch(watch==null&&!watchTimer.IsEnabled&&inCall&&!playing&&CanShare&&shareGame.IsEnabled&&
                status.Text.Contains("通話は続いています")&&TimeUp(lastSound+90000,true),"sharing stops, the call goes on with its silence limit");

            SelectTestGame(game.Select());game.Valid=false;await WatchTick();
            VerifyWatch(watch==null&&inCall&&audio.Spoken.StartsWith("画面の共有が止まった"),"losing the game is said and does not hang up");
            audio.Done();audio.Done();
            VerifyWatch(current==null&&game.Calls==2&&History.Count%2==0,"the notice is not part of the talk");
            Pause();
            VerifyWatch(!inCall&&History.Count%2==0,"hang up");
            History.Clear();SetMode(1);
        }

        // A call goes on without this window. What needs the window stops.
        async Task TestClosed(GameWatchTests.Audio audio)
        {
            SetMode(0);
            VerifyWatch(CallLabel==null&&Pose=="idle","nothing to show without a call");
            ++session;inCall=handsFree=listening=true;Controls();
            VerifyWatch(CallLabel=="通話の準備中…","not listening yet");
            LocalEvent("listening","");
            VerifyWatch(CallLabel=="● 通話中","microphone on");
            var game=new GameWatchTests.Game{Ms=5000,Pending=new TaskCompletionSource<string>()};SelectTestGame(game.Select());
            Hide();
            VerifyWatch(!OnScreen&&inCall&&watch!=null&&CallLabel=="● 通話中 · 共有中","closing keeps the call and the picture");
            LocalEvent("speech","");LocalEvent("text","これ何？");
            await UntilWatch(()=>game.Calls==1);
            VerifyWatch(game.Last.Picture!=null&&Pose=="think","thinks about the picture");
            game.Pending.SetResult(game.Response);game.Pending=null;
            await UntilWatch(()=>playing);
            VerifyWatch(audio.Spoken==game.Response&&Pose=="speak","answers");
            audio.Done();
            VerifyWatch(Pose=="listen"&&History.Count==2,"back to listening");
            game.Ms+=31000;game.Color=Color.Red;game.Response="足場の縁に色を付けてみよう。";await WatchTick();
            VerifyWatch(game.Calls==2&&audio.Spoken==game.Response&&History.Count==4,"suggestions go on");
            audio.Done();
            EndSharing("画面共有を終了しました。");
            VerifyWatch(inCall&&!TimeUp(lastSound+600000,false)&&TimeUp(lastSound+90000,true)&&TimeUp(1800000,false),
                "silence counts only in front, the whole call is still limited");
            audio.Spoken=null;LocalEvent("text","ストップ");
            VerifyWatch(!inCall&&News==null&&audio.Spoken==null&&CallLabel==null,"stopped by voice without a notice");

            Show();++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");
            Hide();VoiceError("音声認識が応答しません。");
            VerifyWatch(!inCall&&News=="通話が終了しました"&&playing&&audio.Spoken.StartsWith("ごめん、通話が切れ"),"a lost call is said and stays on the pet");
            audio.Done();
            VerifyWatch(!playing&&News!=null&&status.Text.StartsWith("音声認識"),"the reason waits in the window");
            Show();VerifyWatch(OnScreen&&News==null,"seen");
            ++session;inCall=handsFree=listening=true;Controls();Hide();audio.Spoken=null;
            EndCall("画面をロックしたので、通話を終了しました。");
            VerifyWatch(!handsFree&&News!=null&&audio.Spoken==null&&status.Text.StartsWith("画面をロック"),"locked PC");
            EndCall("");VerifyWatch(status.Text.StartsWith("画面をロック"),"only a call can be ended");

            Show();listening=dictation=true;Hide();
            VerifyWatch(!listening&&!dictation,"dictation needs the window");
            Show();SelectTestGame(game.Select());Hide();
            VerifyWatch(watch==null,"sharing without a call needs the window");
            Show();History.Clear();
            initializing=true;ProviderId=0;initializing=false;SetMode(0);
            entry.Text="こんにちは";Submit();Hide();
            VerifyWatch(pending!=null,"a reply on its way is not thrown away");
            await UntilWatch(()=>pending==null);
            VerifyWatch(History.Count==2&&News=="返事が届きました","the pet tells about it");
            Show();VerifyWatch(News==null,"read");
            History.Clear();
            initializing=true;ProviderId=1;initializing=false;SetMode(1);key.Password="local-fixture";
        }
    }
}
