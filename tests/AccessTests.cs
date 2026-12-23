using System;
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
    // Purely local. Model replies are supplied by the fixture, all files are synthetic.
    internal static class AccessTests
    {
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        const string Player="src/player.js", SelectPlayer="[\"src/player.js\"]";
        const string Request="体力を増やして";
        const string Initial="const speed = 2;\r\nconst hp = 1;\r\ntick();\r\ntick();\r\n";
        static readonly CancellationToken None=CancellationToken.None;

        internal static void Check(bool ok,string description)
        {
            if(!ok)throw new Exception("Access: "+description);
        }
        sealed class Quiet : IVoice
        {
            public double Mouth {get{return -1;}}
            public void Listen(Action<string> done,Action<string> fail){throw new Exception("unexpected microphone");}
            public void ListenAuto(Action<string> done,Action<string> fail){throw new Exception("unexpected call");}
            public void Speak(string value,Action done,Action<string> fail){throw new Exception("unexpected speech");}
            public void Stop(){}
            public void Dispose(){}
        }
        static object Change(string path,string before,string after)
        {
            return new {path,before,after};
        }
        static string Proposal(params object[] changes)
        {
            return Json.Serialize(new {summary="体力を調整",changes});
        }
        static string Run(ProjectStage stage,bool edit,Development.Query query,CancellationToken token)
        {
            return Development.Propose(stage,Request,edit,query,token).GetAwaiter().GetResult();
        }
        static void Reject(ProjectStage stage,string files,string result,string reason)
        {
            int calls=0;
            try{
                Run(stage,true,(rules,input,ct)=>Task.FromResult(++calls==1?files:result),None);
            }catch(InvalidOperationException){
                Check(stage.Review(None)==""&&calls==(result==null?1:2),"rejection left changes or sent unexpected content: "+reason);
                return;
            }
            throw new Exception("Unexpectedly accepted "+reason);
        }
        static void Cancelled(ProjectStage stage,int at)
        {
            using(var stop=new CancellationTokenSource()){
                int calls=0;
                if(at==0)stop.Cancel();
                try{
                    Run(stage,true,delegate(string rules,string input,CancellationToken token){
                        Check(token==stop.Token,"same cancellation token");
                        if(++calls==at)stop.Cancel();
                        return Task.FromResult(calls==1?SelectPlayer:Proposal(Change(Player,"speed = 2","speed = 3")));
                    },stop.Token);
                }catch(OperationCanceledException){
                    Check(stop.IsCancellationRequested&&calls==at&&stage.Review(None)=="","cancelled at "+at);
                    return;
                }
                throw new Exception("Cancellation ignored");
            }
        }

        static void Project(string root)
        {
            string player=Path.Combine(root,Player);
            Directory.CreateDirectory(Path.GetDirectoryName(player));
            File.WriteAllText(player,Initial,new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(root,"readme.md"),"UNREQUESTED_CONTENT");
            File.WriteAllText(Path.Combine(root,".env.txt"),"NEVER_INCLUDE");
            File.WriteAllText(Path.Combine(root,"large.md"),new string('z',180001));
            using(var stage=ProjectStage.Create(root,None)){
                int calls=0;
                string read=Run(stage,false,delegate(string rules,string input,CancellationToken token){
                    var request=Json.Deserialize<Map>(input);
                    Check((string)request["依頼"]==Request&&request.Count==2&&!input.Contains("UNREQUESTED_CONTENT")&&
                        !input.Contains(".env")&&!input.Contains("NEVER_INCLUDE")&&!input.Contains(Path.GetFileName(root)),
                        "no private files, extra context or absolute paths");
                    if(++calls==1){
                        Check(((string)request["一覧"]).Contains(Player)&&!input.Contains("speed"),"names only in first request");
                        return Task.FromResult("[\"src/player.js\",\"SRC/PLAYER.JS\"]");
                    }
                    var sources=(Map)request["資料"];
                    Check(sources.Count==1&&(string)sources[Player]==Initial&&rules.Contains("読み取り専用"),
                        "deduplicated requested source only");
                    return Task.FromResult(Proposal(Change(Player,"speed = 2","speed = 9")));
                },None);
                Check(calls==2&&read.Contains("speed = 9")&&stage.Review(None)=="","read-only JSON is just text");
                foreach(var path in new[]{"../player.js","src/../player.js","/src/player.js",@"C:\src\player.js",
                    @"\\host\path\a.js","a//b.js",".env.txt","src/player.js:extra","missing.md"})
                    Reject(stage,Json.Serialize(new[]{path}),null,"selection "+path);
                Reject(stage,"bad-json",null,"invalid selection");
                Reject(stage,"[null]",null,"null path");
                Reject(stage,Json.Serialize(Enumerable.Repeat(Player,9).ToArray()),null,"selection count");
                Reject(stage,"[\"large.md\"]",null,"selection too large");
                foreach(var path in new[]{"../new.cs",@"..\new.cs","/new.cs","src/./new.cs","src//new.cs",
                    @"C:\new.cs",".claude/settings.json","program.exe","src/node_modules/file.js"})
                    Reject(stage,SelectPlayer,Proposal(Change(path,null,"new")),"edit "+path);
                Reject(stage,SelectPlayer,Proposal(Change(Player,"tick();","run();")),"ambiguous");
                Reject(stage,SelectPlayer,Proposal(Change(Player,"missing","new")),"no match");
                Reject(stage,SelectPlayer,Proposal(Change(Player,"","new")),"empty before");
                Reject(stage,SelectPlayer,Proposal(Change(Player,null,"new")),"replace requested file as new");
                Reject(stage,SelectPlayer,Proposal(Change("README.md",null,"new")),"replace unrequested file as new");
                Reject(stage,SelectPlayer,Proposal(Change("readme.md","UNREQUESTED_CONTENT","new")),"unrequested edit");
                Reject(stage,SelectPlayer,Proposal(Change("fresh.py",null," ")),"empty new file");
                Reject(stage,SelectPlayer,Proposal(Change(Player,"hp",null)),"null replacement");
                Reject(stage,SelectPlayer,"{}","missing fields");
                Reject(stage,SelectPlayer,"{broken","broken response");
                Reject(stage,SelectPlayer,Proposal(Change(Player,"speed = 2","speed = 3"),Change(Player,"tick();","bad")),
                    "ambiguous second change");
                Reject(stage,SelectPlayer,Proposal(Enumerable.Range(0,21).Select(i=>Change(i+".cs",null,"new")).ToArray()),
                    "too many files");
                Cancelled(stage,0);Cancelled(stage,1);Cancelled(stage,2);
                Check(File.ReadAllText(player)==Initial,"unmodified after rejections and cancellation");

                string result=Proposal(
                    Change(Player,"const speed = 2;\nconst hp = 1;","const speed = 2;\nconst hp = 2;"),
                    Change(Player,"hp = 2","hp = 3"),Change("notes/next.md",null,"次はジャンプ"));
                calls=0;
                string report=Run(stage,true,(rules,input,token)=>Task.FromResult(
                    "```json\n"+(++calls==1?SelectPlayer:result)+"\n```"),None);
                string added=Path.Combine(root,@"notes\next.md");
                Check(calls==2&&report=="体力を調整"&&File.ReadAllText(player)==Initial&&!File.Exists(added),
                    "only stage is edited before review");
                string review=stage.Review(None);
                Check(review.Contains("- const hp = 1;")&&review.Contains("+ const hp = 3;")&&
                    review.Contains("次はジャンプ")&&!File.Exists(added),"review actual changes");
                stage.Apply(None);
                Check(File.ReadAllText(player)==Initial.Replace("hp = 1","hp = 3")&&File.ReadAllText(added)=="次はジャンプ"&&
                    File.ReadAllBytes(player).Take(3).SequenceEqual(new UTF8Encoding(true).GetPreamble()),"approved edit, CRLF, BOM and addition");
            }
            using(var stage=ProjectStage.Create(root,None)){
                int calls=0;
                Run(stage,true,delegate(string rules,string input,CancellationToken token){
                    if(++calls==1)return Task.FromResult("[]");
                    Check(((Map)Json.Deserialize<Map>(input)["資料"]).Count==0,"new file without reading existing code");
                    return Task.FromResult(Proposal(Change("new.cs",null,"// example")));
                },None);
                Check(stage.Review(None).Contains("new.cs"),"new-file-only proposal");
            }
            Check(!File.Exists(Path.Combine(root,"new.cs")),"discard without applying");
        }
        [STAThread] static int Main()
        {
            string temp=Path.GetFullPath(Path.GetTempPath());
            string root=Path.Combine(temp,"TamaAccess-"+Guid.NewGuid().ToString("N"));
            try{
                Project(root);
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var chat=new Chat(delegate{},new Quiet(),"access-test-"+Guid.NewGuid().ToString("N"));
                try{chat.TestAccess();}
                finally{chat.Finish();app.Shutdown();}
                Console.WriteLine("PASS: offline project selection, staged proposals, cancellation and web permission boundaries");
                return 0;
            }catch(Exception error){Console.Error.WriteLine(error);return 1;}
            finally{
                if(Path.GetFullPath(root)==root&&root.StartsWith(temp+"TamaAccess-",StringComparison.Ordinal)&&Directory.Exists(root))
                    Directory.Delete(root,true);
            }
        }
    }

    internal sealed partial class Chat
    {
        internal void TestAccess()
        {
            var check=(Action<bool,string>)AccessTests.Check;
            check(!OnScreen&&talks==null&&!webAllowed,"isolated hidden chat");
            // Skip the SelectionChanged key loader for API connections.
            foreach(int id in new[]{0,1,2,4,5,6}){
                initializing=true;ProviderId=id;initializing=false;SetMode(0);
                AllowWeb(true);
                check(!webAllowed&&!CanSearch(null)&&!SearchAvailable&&key.Password.Length==0,"unsupported connection "+id);
                check(access.Visibility==(LiveMode?Visibility.Collapsed:Visibility.Visible),"voice-only visibility");
            }
            ProviderId=7;
            check(UsePlan&&!WithKey&&!UseCodex&&ModelFor(7)==Brain.Opus56&&AccessCost.Contains("契約枠"),"plan is separate");
            check(!CanSearch(null)&&SearchAvailable,"web starts off");
            History.Add("plan-only");History.Add("plan reply");
            AllowWeb(true);
            check(CanSearch(null)&&CallWay()==0,"plan search uses current connection");
            foreach(string name in new[]{"a.cs","a.jpg"}){
                StageItem(new Attachment{Name=name,Data="sample"},false);
                check(!CanSearch(attachment)&&access.Content.ToString().Contains("休止"),"web paused for "+name);
                RemoveAttachment();check(CanSearch(null),"attachment removed");
            }
            watch=new GameWatch("fixture",false,0,()=>true,()=>false,()=>{throw new Exception("capture");},
                (shot,ct)=>{throw new Exception("request");});
            AccessControls(true);
            check(!CanSearch(null)&&access.Content.ToString().Contains("休止"),"no web during screen sharing");
            watch.Stop();watch=null;AllowWeb(false);
            check(!CanSearch(null),"manual revocation");
            AllowWeb(true);ProviderId=3;
            check(UseCodex&&!WithKey&&!webAllowed&&History.Count==0,"switch clears permission and isolates provider history");
            AllowWeb(true);check(CanSearch(null)&&CallWay()==0,"Codex opt-in");
            SetMode(1);check(!CanSearch(null),"topic switch");
            AllowWeb(true);ScreenChanged();
            check(!webAllowed&&!CanSearch(null),"hidden conversation revokes web permission");
            SetMode(0);ProviderId=7;
            check(History.Count==2&&History[0]=="plan-only"&&!webAllowed,"return without regrant");
            string off=CodexChat.FlagsFor(false),on=CodexChat.FlagsFor(true);
            check(off.Contains("web_search=disabled")&&on.Contains("web_search=live")&&
                off.Replace("web_search=disabled","web_search=live")==on,"only search flag changes");
            foreach(string flag in new[]{"--ephemeral","--sandbox read-only","--disable shell_tool","--disable unified_exec",
                "--disable hooks","--disable apps","--disable plugins","--disable computer_use","--disable browser_use"})
                check(on.Contains(flag),"retain "+flag);
        }
    }
}
