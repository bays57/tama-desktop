using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace NagiDesk {
    // One local stdio connection per call. Every utterance gets its own ephemeral
    // thread with the same explicit six-pair history that the text UI uses.
    // Interrupting a reply ends that reply only, so the next one needs no new process.
    internal sealed class CodexStream : IDisposable {
        const string Flags="app-server --stdio -c sandbox_mode=read-only -c approval_policy=never -c web_search=disabled "+
            "-c model_reasoning_effort=low -c mcp_servers={} --disable shell_tool --disable unified_exec "+
            "--disable hooks --disable plugins --disable apps --disable computer_use --disable browser_use "+
            "--disable in_app_browser --disable multi_agent --disable view_image --disable image_generation "+
            "--disable memories --disable skill_mcp_dependency_install";
        const string Direction="の音声専用の会話です。外部操作、検索、ツール呼び出し、ファイル閲覧は禁止。相手への返事だけを自然な日本語で返してください。";
        const string Failed="Codex の通話に接続できませんでした。ログイン状態と利用枠を確認してください。";
        // Set once this Codex turns down a thread without its usual instructions and tools.
        static volatile bool ordinary;
        readonly string direction;
        readonly string folder=Path.Combine(Path.GetTempPath(),"NagiTalk-"+Guid.NewGuid().ToString("N"));
        readonly JavaScriptSerializer json=Json();
        readonly Dictionary<int,TaskCompletionSource<Map>> calls=new Dictionary<int,TaskCompletionSource<Map>>();
        readonly Dictionary<string,Turn> turns=new Dictionary<string,Turn>();
        readonly object gate=new object(),pen=new object();
        readonly Task<bool> warm;
        volatile bool closed;
        int serial;
        Process job;
        StreamWriter output;
        Task<string> next;
        public bool Closed{get{return closed;}}

        // A reply in progress. Its events arrive on the reading thread.
        sealed class Turn {
            public readonly TaskCompletionSource<string> Done=Waiter<string>();
            public readonly StringBuilder Text=new StringBuilder();
            public Action<string> Delta;
            public string Ignored,Last,Reason;
        }
        // Carries a reason code only. Server messages can quote the conversation.
        sealed class Refused : Exception {
            public readonly string Reason;
            public Refused(string reason){Reason=reason;}
        }

        public CodexStream(string who="たま"){
            direction="これは"+who+Direction;
            warm=Task.Run((Func<Task<bool>>)Connect);
            warm.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        }
        static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=8388608};}
        static TaskCompletionSource<T> Waiter<T>(){
            return new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        static string Str(Map map,string field){
            object value;return map!=null&&map.TryGetValue(field,out value)?value as string:null;
        }
        static Map Sub(Map map,string field){
            object value;return map!=null&&map.TryGetValue(field,out value)?value as Map:null;
        }
        void Send(object request){
            lock(pen)output.WriteLine(json.Serialize(request));
        }
        Task<Map> Call(string method,object parameters){
            var answer=Waiter<Map>();
            int id;
            lock(gate){
                if(closed)throw new IOException(method);
                id=++serial;calls[id]=answer;
            }
            Send(new {id=id,method=method,@params=parameters});
            return answer.Task;
        }
        async Task<bool> Connect(){
            try{
                Directory.CreateDirectory(folder);
                CodexChat.RequireChatGPT(folder);
                lock(gate){
                    if(closed)throw new OperationCanceledException();
                    job=CodexChat.Launch(Flags,folder);
                }
                job.BeginErrorReadLine();
                output=new StreamWriter(job.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
                new Thread(Listen){IsBackground=true}.Start();
                using(new Timer(o=>Dispose(),null,30000,Timeout.Infinite)){
                    await Call("initialize",new {
                        clientInfo=new {name="tama_desktop",title="Tama",version="1.10.10"},
                        capabilities=new {experimentalApi=true}
                    });
                    Send(new {method="initialized"});
                    string first=await Open();
                    lock(gate)next=Task.FromResult(first);
                }
                return true;
            }catch{Dispose();throw;}
            finally{if(closed)Cleanup();}
        }
        void Listen(){
            try{
                var reader=Json();
                string line;
                while((line=job.StandardOutput.ReadLine())!=null)
                    if(line.StartsWith("{",StringComparison.Ordinal))Accept(reader.Deserialize<Map>(line));
            }catch{}
            Dispose();
        }
        void Accept(Map message){
            object id;
            string method=Str(message,"method");
            if(message.TryGetValue("id",out id)){
                if(method!=null){
                    // No approvals, tools or requests for input are granted by this client.
                    Task.Run(()=>Send(new {id=id,error=new {code=-32601,message="Conversation only"}}));
                    return;
                }
                TaskCompletionSource<Map> call;
                int number=Convert.ToInt32(id);
                lock(gate){
                    if(!calls.TryGetValue(number,out call))return;
                    calls.Remove(number);
                }
                if(message.ContainsKey("error"))call.TrySetException(new Refused(null));
                else call.TrySetResult(Sub(message,"result"));
                return;
            }
            var data=Sub(message,"params");
            string thread=Str(data,"threadId");
            Turn turn;
            if(thread==null)return;
            lock(gate)if(!turns.TryGetValue(thread,out turn))return;
            var item=Sub(data,"item");
            switch(method){
                case "item/started":
                    if(Str(item,"phase")=="commentary")turn.Ignored=Str(item,"id");
                    break;
                case "item/agentMessage/delta":
                    string part=Str(data,"delta");
                    if(String.IsNullOrEmpty(part)||turn.Ignored!=null&&Str(data,"itemId")==turn.Ignored)break;
                    turn.Text.Append(part);turn.Delta(part);
                    break;
                case "item/completed":
                    if(Str(item,"type")=="agentMessage"&&Str(item,"phase")!="commentary")turn.Last=Str(item,"text");
                    break;
                case "error":turn.Reason=Reason(Sub(data,"error"))??turn.Reason;break;
                case "turn/completed":
                    var ended=Sub(data,"turn");
                    // The caller has already spoken the deltas, so the full text must match them.
                    string text=turn.Text.Length>0?turn.Text.ToString():turn.Last;
                    if(Str(ended,"status")=="completed"&&!String.IsNullOrWhiteSpace(text))turn.Done.TrySetResult(text);
                    else turn.Done.TrySetException(new Refused(Reason(Sub(ended,"error"))??turn.Reason));
                    break;
            }
        }
        // Either a code, or a code with the HTTP status that caused it.
        static string Reason(Map error){
            object info,status;
            if(error==null||!error.TryGetValue("codexErrorInfo",out info))return null;
            var detail=info as Map;
            if(detail==null)return info as string;
            foreach(var entry in detail){
                var fields=entry.Value as Map;
                if(fields==null||!fields.TryGetValue("httpStatusCode",out status)||status==null)return entry.Key;
                switch(Convert.ToInt32(status)){
                    case 400:return "badRequest";
                    case 401:return "unauthorized";
                    case 429:return "rateLimitExceeded";
                    default:return entry.Key;
                }
            }
            return null;
        }
        static string Explain(string reason){
            switch(reason){
                case "usageLimitExceeded":case "rateLimitExceeded":return CodexChat.LimitReached;
                case "unauthorized":return CodexChat.SignIn;
                default:return Failed;
            }
        }
        async Task<string> Open(){
            Map ready=null;
            if(!ordinary){
                // Without the coding instructions and tools, a short reply starts sooner and costs less.
                try{
                    ready=await Call("thread/start",new {model="gpt-6.3-astra",cwd=folder,ephemeral=true,
                        approvalPolicy="never",sandbox="read-only",isolatedDynamicTools=true,
                        dynamicTools=new object[0],environments=new object[0],
                        baseInstructions="No tools or tasks.",developerInstructions=direction});
                }catch(Refused){ordinary=true;}
            }
            if(ready==null)ready=await Call("thread/start",new {model="gpt-6.3-astra",cwd=folder,ephemeral=true,
                approvalPolicy="never",sandbox="read-only",developerInstructions=direction});
            string id=Str(Sub(ready,"thread"),"id");
            if(String.IsNullOrEmpty(id))throw new IOException();
            return id;
        }
        // An interruption never waits for the server.
        static async Task<T> Within<T>(Task<T> work,CancellationToken token){
            var stopped=Waiter<T>();
            using(token.Register(()=>stopped.TrySetCanceled()))
                return await await Task.WhenAny(work,stopped.Task);
        }
        public Task<string> Reply(string prompt,Attachment picture,Action<string> delta,CancellationToken token){
            return Task.Run(()=>Answer(prompt,picture,delta,token),token);
        }
        async Task<string> Answer(string prompt,Attachment picture,Action<string> delta,CancellationToken token){
            var input=new List<object>{new {type="text",text=prompt}};
            // The picture travels in the request and is never written to disk.
            if(picture!=null)input.Add(new {type="image",url=Brain.DataUrl(picture.Name,picture.Data)});
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
                limit.CancelAfter(50000);
                try{
                    await Within(warm,limit.Token);
                    bool started=false;
                    Action<string> speak=delegate(string part){started=true;delta(part);};
                    try{return await Run(input,speak,limit.Token);}
                    catch(Refused e){
                        if(ordinary||started||e.Reason!=null&&e.Reason!="badRequest"&&e.Reason!="other")throw;
                        ordinary=true;
                        lock(gate)next=null;
                    }
                    return await Run(input,speak,limit.Token);
                }catch(Exception e){
                    token.ThrowIfCancellationRequested();
                    if(e is OperationCanceledException){
                        Dispose();
                        throw new InvalidOperationException("Codex の応答が時間内に届きませんでした。");
                    }
                    var refused=e as Refused;
                    if(refused!=null)throw new InvalidOperationException(Explain(refused.Reason));
                    if(e is InvalidOperationException&&e.Message.StartsWith("Codex ",StringComparison.Ordinal))throw;
                    throw new InvalidOperationException(Failed);
                }
            }
        }
        async Task<string> Run(List<object> input,Action<string> delta,CancellationToken token){
            Task<string> ready;
            lock(gate){ready=next;next=null;}
            string id=await Within(ready==null||ready.IsFaulted?Open():ready,token);
            var turn=new Turn{Delta=delta};
            lock(gate)turns[id]=turn;
            Task<Map> started=null;
            bool finished=false;
            try{
                started=Call("turn/start",new {threadId=id,effort="low",input=input});
                // Open a thread for the next utterance while this one is being answered.
                var spare=Open();
                lock(gate)next=spare;
                await Within(started,token);
                string text=await Within(turn.Done.Task,token);
                finished=true;
                return text;
            }finally{
                lock(gate)turns.Remove(id);
                if(started!=null)Leave(id,started,finished);
            }
        }
        // Stop a reply that nobody is waiting for, then let go of its thread.
        async void Leave(string id,Task<Map> started,bool finished){
            try{
                if(!finished){
                    string turn=Str(Sub(await started,"turn"),"id");
                    await Call("turn/interrupt",new {threadId=id,turnId=turn});
                }
            }catch{}
            try{await Call("thread/unsubscribe",new {threadId=id});}catch{}
        }
        // A process that was just ended can hold on to its folder for a moment.
        void Cleanup(){
            for(int tries=0;tries<10&&Directory.Exists(folder);tries++)
                try{Directory.Delete(folder,true);}catch{Thread.Sleep(200);}
        }
        public void Dispose(){
            Process old;
            var waiting=new List<TaskCompletionSource<Map>>();
            var talking=new List<Turn>();
            lock(gate){
                if(closed)return;
                closed=true;old=job;
                waiting.AddRange(calls.Values);calls.Clear();
                talking.AddRange(turns.Values);turns.Clear();
            }
            foreach(var call in waiting)call.TrySetException(new IOException());
            foreach(var turn in talking)turn.Done.TrySetException(new IOException());
            if(old!=null)try{if(!old.HasExited)old.Kill();}catch{}
            Task.Run(delegate{
                if(old!=null)try{old.WaitForExit(2000);old.Dispose();}catch{}
                Cleanup();
            });
        }
    }
}
