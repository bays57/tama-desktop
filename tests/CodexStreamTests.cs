using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace NagiDesk
{
    // Offline. This program also plays codex.exe, so no account, network or quota is used.
    internal static class CodexStreamTests
    {
        const string RoomName="TAMA_TEST_CODEX";
        internal static readonly string Room=Environment.GetEnvironmentVariable(RoomName)??
            Path.Combine(Path.GetTempPath(),"TamaCodexTest-"+Guid.NewGuid().ToString("N"));
        internal static readonly Attachment Picture=new Attachment{Name="gameplay.jpg",Data=Convert.ToBase64String(new byte[300000])};

        internal static void Check(bool ok,string label){if(!ok)throw new Exception("Codex: "+label);}
        internal static void Flag(string name,bool on=true)
        {
            string path=Path.Combine(Room,name);
            if(on)File.WriteAllText(path,"");else File.Delete(path);
        }
        // Written by the stand-in while the test reads it.
        static FileStream OpenLog(FileMode mode,FileAccess access)
        {
            return new FileStream(Path.Combine(Room,"log"),mode,access,FileShare.ReadWrite);
        }
        internal static string[] Log()
        {
            using(var reader=new StreamReader(OpenLog(FileMode.OpenOrCreate,FileAccess.Read)))
                return reader.ReadToEnd().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
        }
        internal static int Count(string row){return Log().Count(x=>x==row);}
        internal static void Until(Func<bool> done,string label)
        {
            var time=Stopwatch.StartNew();
            while(!done()){
                if(time.ElapsedMilliseconds>8000)throw new TimeoutException("Codex: "+label);
                Thread.Sleep(10);
            }
        }
        static string Ask(CodexStream app,string words,List<string> parts=null,Attachment picture=null,CancellationToken token=default(CancellationToken))
        {
            return app.Reply(words,picture,part=>{if(parts!=null)lock(parts)parts.Add(part);},token).GetAwaiter().GetResult();
        }
        static string Problem(Action act)
        {
            try{act();}catch(InvalidOperationException e){return e.Message;}
            throw new Exception("Codex: expected a refusal");
        }

        static void Launching()
        {
            string root=Path.Combine(Room,"local"),bin=Path.Combine(root,"OpenAI","Codex","bin");
            Check(CodexChat.Locate(root,null).Count==0,"nothing installed");
            var expected=new List<string>{"packaged"};
            foreach(string version in new[]{"new","old"}){
                var file=Path.Combine(bin,version,"codex.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,"not a program");
                File.SetLastWriteTimeUtc(file,new DateTime(2026,version=="new"?12:3,1,0,0,0,DateTimeKind.Utc));
                expected.Add(file);
            }
            Directory.CreateDirectory(Path.Combine(bin,"empty"));
            string standalone=Path.Combine(root,"Programs","OpenAI","Codex","bin","codex.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(standalone));File.WriteAllText(standalone,"not a program");
            expected.Add(standalone);
            Check(CodexChat.Locate(root,"packaged").SequenceEqual(expected),"installed version first, then the newest copy");

            // A path that is gone, one that Windows refuses and one that is damaged.
            string self=System.Reflection.Assembly.GetExecutingAssembly().Location;
            CodexChat.Programs=()=>new List<string>{Path.Combine(bin,"gone","codex.exe"),bin,standalone,self};
            CodexChat.RequireChatGPT(Room);
            CodexChat.Programs=()=>new List<string>{bin,standalone};
            string refusal=Problem(()=>CodexChat.RequireChatGPT(Room));
            Check(refusal.Contains("Codex アプリを一度開いて")&&refusal.Contains("Windows のエラー "),"what to do when none can start, and why");
            using(var app=new CodexStream())
                Check(Problem(()=>Ask(app,"こんにちは")).Contains("Codex アプリを一度開いて")&&app.Closed,"same advice in a call");
            CodexChat.Programs=()=>new List<string>{self};
        }

        static void Streaming()
        {
            using(var app=new CodexStream()){
                var parts=new List<string>();
                Check(Ask(app,"こんにちは",parts)=="やあ。元気？"&&parts.SequenceEqual(new[]{"やあ。","元気？"}),"deltas without commentary");
                Check(Ask(app,"見える？",null,Picture)=="400000文字の image/jpeg","picture inside the request");
                Check(Ask(app,"まとめて")=="まとめて返す。","text without deltas");
                Check(Ask(app,"許可して")=="断られた。","server requests are refused");
                Check(Log().Take(4).SequenceEqual(new[]{"initialize","initialized","thread/start isolated","turn/start"}),
                    "one request per utterance once connected");
                Until(()=>Count("thread/unsubscribe")==4,"finished threads are released");

                parts.Clear();
                using(var stop=new CancellationTokenSource()){
                    var reply=app.Reply("待たせて",null,part=>{lock(parts)parts.Add(part);},stop.Token);
                    Until(()=>{lock(parts)return parts.Count==1;},"first sentence before the rest exists");
                    Check(!reply.IsCompleted,"still answering");
                    var time=Stopwatch.StartNew();
                    stop.Cancel();
                    try{reply.GetAwaiter().GetResult();Check(false,"interrupted");}catch(OperationCanceledException){}
                    Check(time.ElapsedMilliseconds<1000&&!app.Closed,"interruption is immediate and keeps the connection");
                }
                Until(()=>Count("turn/interrupt")==1,"the server stops too");
                parts.Clear();
                Check(Ask(app,"こんにちは",parts)=="やあ。元気？"&&parts.Count==2,"next reply after an interruption");
                Check(Count("initialize")==1&&Count("thread/start ordinary")==0,"same process throughout");

                Check(Problem(()=>Ask(app,"使いすぎ")).Contains("利用枠に達しました"),"usage limit");
                Check(Problem(()=>Ask(app,"混雑")).Contains("利用枠に達しました"),"rate limit status");
                Check(Problem(()=>Ask(app,"ログアウト")).Contains("ChatGPT でログイン"),"signed out");
                Check(Problem(()=>Ask(app,"通信エラー"))=="Codex の通話に接続できませんでした。ログイン状態と利用枠を確認してください。"&&
                    Count("thread/start ordinary")==0,"no server message is shown or retried");
                Check(Ask(app,"こんにちは")=="やあ。元気？","an error does not end the connection");

                var lost=app.Reply("落ちて",null,delegate{},CancellationToken.None);
                Check(Problem(()=>lost.GetAwaiter().GetResult()).StartsWith("Codex の通話に接続できませんでした")&&app.Closed,"lost process");
                Check(Problem(()=>Ask(app,"こんにちは")).StartsWith("Codex "),"closed");
            }
            int id;
            using(var app=new CodexStream()){
                id=Int32.Parse(Ask(app,"番号"));
                Check(Alive(id),"process");
            }
            Until(()=>!Alive(id),"hanging up ends the process");
            var folders=Directory.GetFiles(Room,"folder-*").Select(File.ReadAllText).ToArray();
            Until(()=>folders.Length>1&&!folders.Any(Directory.Exists),"private folders are removed");

            Flag("key");
            using(var app=new CodexStream())Check(Problem(()=>Ask(app,"こんにちは")).Contains("ChatGPT でログイン"),"never bill an API key");
            Flag("key",false);

            // These two leave the ordinary thread selected, so they come last.
            Flag("strict");
            using(var app=new CodexStream()){
                var parts=new List<string>();
                Check(Ask(app,"こんにちは",parts)=="やあ。元気？"&&parts.Count==2&&Count("thread/start ordinary")>0,"a refused bare thread is replaced");
            }
            Flag("strict",false);
            int bare=Count("thread/start isolated");
            using(var app=new CodexStream()){
                Check(Ask(app,"こんにちは")=="やあ。元気？"&&Count("thread/start isolated")==bare,"and remembered");
            }
        }
        static bool Alive(int id)
        {
            try{using(var process=Process.GetProcessById(id))return !process.HasExited;}
            catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
        }

        [STAThread] static int Main(string[] args)
        {
            if(args.Length>0)return new FakeCodex().Run(args);
            Environment.SetEnvironmentVariable(RoomName,Room);
            Directory.CreateDirectory(Room);
            int code=1;
            try{
                Launching();Streaming();
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                app.Dispatcher.BeginInvoke(new Action(async delegate{
                    Chat chat=null;
                    try{
                        var audio=new Speaker();
                        chat=new Chat(delegate{},audio,"test-stream-"+Guid.NewGuid().ToString("N")){
                            ShowInTaskbar=false,ShowActivated=false,Topmost=false,Opacity=0
                        };
                        chat.Show();
                        await chat.TestSharedCall(audio);
                        code=0;
                    }catch(Exception e){Console.Error.WriteLine(e);}
                    finally{if(chat!=null)chat.Finish();app.Shutdown(code);}
                }));
                app.Run();
                if(code==0)Console.WriteLine("PASS: Codex launch fallback, streamed replies with pictures, interruption, limits, lost connections and shared calls");
            }catch(Exception e){Console.Error.WriteLine(e);code=1;}
            finally{try{Directory.Delete(Room,true);}catch(IOException){}}
            return code;
        }

        internal sealed class Speaker : IVoice
        {
            internal readonly List<string> Spoken=new List<string>();
            internal Action Done;
            public double Mouth{get{return 0;}}
            public void Listen(Action<string> heard,Action<string> error){throw new Exception("Unexpected recognition");}
            public void ListenAuto(Action<string> heard,Action<string> error){throw new Exception("Unexpected recognition");}
            public void Speak(string text,Action done,Action<string> error){Spoken.Add(text);Done=done;}
            public void Stop(){Done=null;}
            public void Dispose(){Stop();}
            internal void Finish(){var done=Done;Done=null;done();}
        }

        // Answers in the shape of the real app-server. The words it is given choose what happens.
        sealed class FakeCodex
        {
            readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=8388608};
            readonly object pen=new object();
            readonly Stream output=Console.OpenStandardOutput();
            readonly HashSet<string> bare=new HashSet<string>(),stopped=new HashSet<string>();
            int threads,turns;
            volatile bool refused;

            static bool Flagged(string name){return File.Exists(Path.Combine(Room,name));}
            void Send(object message)
            {
                var row=new UTF8Encoding(false).GetBytes(json.Serialize(message)+"\n");
                lock(pen){output.Write(row,0,row.Length);output.Flush();}
            }
            void Event(string method,object parameters){Send(new{method,@params=parameters});}

            internal int Run(string[] args)
            {
                if(args[0]=="login"){Console.Error.WriteLine("Logged in using "+(Flagged("key")?"an API key":"ChatGPT"));return 0;}
                if(args[0]!="app-server")return 2;
                File.WriteAllText(Path.Combine(Room,"folder-"+Guid.NewGuid().ToString("N")),Environment.CurrentDirectory);
                string line;
                using(var input=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false)))
                while((line=input.ReadLine())!=null)Accept(json.Deserialize<Map>(line));
                return 0;
            }
            void Accept(Map message)
            {
                object value;
                if(!message.TryGetValue("method",out value)){refused=message.ContainsKey("error");return;}
                string method=(string)value;
                object id=message.TryGetValue("id",out value)?value:null;
                var data=message.TryGetValue("params",out value)?(Map)value:null;
                bool isolated=method=="thread/start"&&data.ContainsKey("isolatedDynamicTools");
                using(var log=new StreamWriter(OpenLog(FileMode.Append,FileAccess.Write)))
                    log.Write(method+(method!="thread/start"?"":isolated?" isolated":" ordinary")+"\n");
                switch(method){
                    case "initialized":return;
                    case "thread/start":
                        string thread="thread-"+ ++threads;
                        if(isolated)lock(bare)bare.Add(thread);
                        Send(new{id,result=new{thread=new{id=thread,ephemeral=true}}});
                        Event("thread/started",new{thread=new{id=thread}});return;
                    case "turn/start":Task.Run(()=>Turn(id,data));return;
                    case "turn/interrupt":
                        lock(stopped)stopped.Add((string)data["turnId"]);
                        Send(new{id,result=new{}});return;
                    default:Send(new{id,result=new{}});return;
                }
            }
            void Turn(object id,Map data)
            {
                string threadId=(string)data["threadId"],turnId="turn-"+Interlocked.Increment(ref turns);
                var input=(IList)data["input"];
                string prompt=(string)((Map)input[0])["text"],image=input.Count>1?(string)((Map)input[1])["url"]:null,words=prompt;
                int start=words.LastIndexOf('\n');
                if(start>=0)words=(string)json.Deserialize<Map>(words.Substring(start))["現在の発言"];
                words=words.Substring(words.LastIndexOf('\n')+1); // Unanswered lines are asked again with the next one.
                Send(new{id,result=new{turn=new{id=turnId,status="inProgress"}}});
                Action<string> say=part=>Event("item/agentMessage/delta",new{threadId,turnId,itemId="answer",delta=part});
                Action<string,object> end=(status,error)=>Event("turn/completed",new{threadId,turn=new{id=turnId,status,error}});
                Action<object> fail=info=>{
                    var error=new{message="private server text",codexErrorInfo=info};
                    Event("error",new{threadId,turnId,willRetry=false,error});end("failed",error);
                };
                bool thin;
                lock(bare)thin=bare.Contains(threadId);
                if(thin&&Flagged("strict")){fail(new{httpConnectionFailed=new{httpStatusCode=400}});return;}
                Event("item/started",new{threadId,turnId,item=new{type="userMessage",id="question",content=input}});
                switch(words){
                    case "使いすぎ":fail("usageLimitExceeded");return;
                    case "混雑":fail(new{responseTooManyFailedAttempts=new{httpStatusCode=429}});return;
                    case "ログアウト":fail("unauthorized");return;
                    case "通信エラー":fail(new{responseStreamDisconnected=new{httpStatusCode=(int?)null}});return;
                    case "落ちて":Environment.Exit(3);return;
                    case "許可して":
                        Send(new{id=900,method="item/commandExecution/requestApproval",@params=new{threadId,turnId}});
                        Until(()=>refused,"refusal");
                        say("断られた。");break;
                    case "まとめて":
                        Event("item/completed",new{threadId,turnId,item=new{type="agentMessage",id="answer",phase="final_answer",text="まとめて返す。"}});break;
                    case "見える？":
                        say(image==null?"見えない。":image.Substring(image.IndexOf(',')+1).Length+"文字の "+image.Substring(5,image.IndexOf(';')-5));break;
                    case "番号":say(Process.GetCurrentProcess().Id.ToString());break;
                    case "待たせて":case "これ見て":
                        say(image!=null?"敵が多いね。":prompt.Contains(GameShot.Ended)?"画面はもう見えない。":"画面はないね。");
                        while(!Flagged("go")){
                            lock(stopped)if(stopped.Contains(turnId)){end("interrupted",null);return;}
                            Thread.Sleep(10);
                        }
                        say("左から回ろう。");break;
                    default:
                        Event("item/started",new{threadId,turnId,item=new{type="agentMessage",id="note",phase="commentary"}});
                        Event("item/agentMessage/delta",new{threadId,turnId,itemId="note",delta="（考え中）"});
                        Event("item/started",new{threadId,turnId,item=new{type="agentMessage",id="answer",phase="final_answer"}});
                        say("やあ。");say("元気？");break;
                }
                end("completed",null);
            }
        }
    }

    internal sealed partial class Chat
    {
        static async Task UntilHeard(Func<bool> done,string label)
        {
            var time=Stopwatch.StartNew();
            while(!done()){
                if(time.ElapsedMilliseconds>8000)throw new TimeoutException("Shared call: "+label);
                await Task.Delay(10);
            }
        }
        // The whole path from recognized words to the voice, with a drawn game and the stand-in Codex.
        internal async Task TestSharedCall(CodexStreamTests.Speaker audio)
        {
            Action<bool,string> check=CodexStreamTests.Check;
            initializing=true;provider.SelectedIndex=3;initializing=false;SetMode(1);
            Color color=Color.Teal;bool open=true;
            Func<GameWatch> game=()=>new GameWatch("test-game",false,0,()=>open,()=>true,delegate{
                using(var bitmap=new Bitmap(320,180)){
                    using(var g=Graphics.FromImage(bitmap))g.Clear(color);
                    return GameFrame.FromBitmap(bitmap,DateTime.UtcNow);
                }
            },ReplyToGame);
            StartWatching(game());
            ++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");

            LocalEvent("speech","");LocalEvent("text","これ見て");
            await UntilHeard(()=>audio.Spoken.Count==1,"first sentence");
            check(audio.Spoken[0]=="敵が多いね。"&&current!=null&&!current.Completed,"speaks while the reply is still being written");
            var connection=speechConnection;
            LocalEvent("speech","");LocalEvent("text","これ見て");
            await UntilHeard(()=>audio.Spoken.Count==2,"answer after an interruption");
            check(audio.Spoken[1]=="敵が多いね。"&&speechConnection==connection&&!connection.Closed,"interrupting keeps the connection");

            ToggleSharing();
            check(watch==null&&inCall&&listening,"sharing stops and the call goes on");
            await UntilHeard(()=>audio.Spoken.Count==3,"the same question without the picture");
            check(audio.Spoken[2]=="画面はもう見えない。","nothing is sent after sharing ends, and Tama knows");
            CodexStreamTests.Flag("go");
            await UntilHeard(()=>current!=null&&current.Completed,"rest of the reply");
            audio.Finish();audio.Finish();
            check(audio.Spoken[3]=="左から回ろう。"&&current==null&&History[History.Count-1]=="画面はもう見えない。左から回ろう。","complete reply");

            StartWatching(game());
            LocalEvent("speech","");LocalEvent("text","これ見て");
            await UntilHeard(()=>audio.Spoken.Count==5,"sharing again in the same call");
            check(audio.Spoken[4]=="敵が多いね。"&&speechConnection==connection,"new picture, same connection");
            audio.Finish();await UntilHeard(()=>audio.Spoken.Count==6,"second sentence");audio.Finish();
            await UntilHeard(()=>current==null&&inCall,"back to listening");

            CodexStreamTests.Flag("go",false);
            LocalEvent("speech","");LocalEvent("text","これ見て");
            await UntilHeard(()=>audio.Spoken.Count==7,"one more question");
            open=false;await WatchTick();
            check(watch==null&&inCall&&audio.Spoken.Count==8&&audio.Spoken[7].StartsWith("画面の共有が止まった"),"a closed game is said at once");
            audio.Finish();await UntilHeard(()=>audio.Spoken.Count==9,"the question still gets an answer");
            check(audio.Spoken[8]=="画面はもう見えない。","without the picture");
            CodexStreamTests.Flag("go");audio.Finish();
            await UntilHeard(()=>audio.Spoken.Count==10,"rest of that answer");audio.Finish();
            await UntilHeard(()=>current==null&&inCall,"listening again");
            open=true;StartWatching(game());audio.Spoken.Clear();

            LocalEvent("speech","");LocalEvent("text","落ちて");
            await UntilHeard(()=>audio.Spoken.Count==1,"apology");
            check(audio.Spoken[0].StartsWith("ごめん")&&inCall&&watch!=null,"one lost answer does not hang up");
            audio.Finish();await UntilHeard(()=>audio.Spoken.Count==2,"rest of the apology");audio.Finish();
            LocalEvent("speech","");LocalEvent("text","こんにちは");
            await UntilHeard(()=>audio.Spoken.Count==3,"new connection");
            check(audio.Spoken[2]=="やあ。"&&speechConnection!=connection,"reconnected");
            Pause();
            check(!inCall&&watch==null&&speechConnection==null&&audio.Done==null,"hanging up ends both");

            StartWatching(game());
            ++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");
            LocalEvent("text","使いすぎ");
            await UntilHeard(()=>!inCall,"first answer refused");
            check(status.Text.Contains("利用枠に達しました")&&watch==null,"a call that never worked says why and ends");
        }
    }
}
