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
    internal sealed class CodexStream : IDisposable {
        const string Flags="app-server --stdio -c sandbox_mode=read-only -c approval_policy=never -c web_search=disabled "+
            "-c model_reasoning_effort=low -c mcp_servers={} --disable shell_tool --disable unified_exec "+
            "--disable hooks --disable plugins --disable apps --disable computer_use --disable browser_use "+
            "--disable in_app_browser --disable multi_agent --disable view_image --disable image_generation "+
            "--disable memories --disable skill_mcp_dependency_install";
        readonly string folder=Path.Combine(Path.GetTempPath(),"NagiTalk-"+Guid.NewGuid().ToString("N"));
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=8388608};
        readonly object gate=new object();
        readonly Task warm;
        volatile bool closed;
        int serial;
        Process job;
        StreamWriter output;
        public CodexStream(){
            warm=Task.Run((Action)Initialize);
            warm.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        }
        static string Str(Map map,string field){
            object value;return map!=null&&map.TryGetValue(field,out value)?value as string:null;
        }
        static Map Sub(Map map,string field){
            object value;return map!=null&&map.TryGetValue(field,out value)?value as Map:null;
        }
        void Send(object request){output.WriteLine(json.Serialize(request));}
        Map Next(){
            string line;
            while((line=job.StandardOutput.ReadLine())!=null){
                if(!line.StartsWith("{"))continue;
                var message=json.Deserialize<Map>(line);
                if(message.ContainsKey("id")&&message.ContainsKey("method")){
                    // No approvals, tools or requests for input are granted by this client.
                    Send(new {id=message["id"],error=new {code=-32601,message="Conversation only"}});
                    continue;
                }
                return message;
            }
            throw new IOException("Codex closed.");
        }
        Map Call(string method,object parameters){
            int n=++serial;
            Send(new {id=n,method=method,@params=parameters});
            for(;;){
                var evt=Next();object id;
                if(!evt.TryGetValue("id",out id)||Convert.ToString(id)!=n.ToString())continue;
                if(evt.ContainsKey("error"))throw new IOException(method);
                return Sub(evt,"result");
            }
        }
        void Initialize(){
            try {
                Directory.CreateDirectory(folder);
                CodexChat.RequireChatGPT(folder);
                lock(gate){
                    if(closed)throw new OperationCanceledException();
                    job=Process.Start(CodexChat.StartInfo(Flags,folder));
                    job.BeginErrorReadLine();
                    output=new StreamWriter(job.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
                }
                using(var timer=new Timer(o=>Dispose(),null,18000,Timeout.Infinite)){
                    Call("initialize",new {clientInfo=new {name="tama_desktop",title="Tama",version="1.10.7"}});
                    Send(new {method="initialized"});
                }
            }catch{Dispose();throw;}
            finally{if(closed)Cleanup();}
        }
        void Cleanup(){try{Directory.Delete(folder,false);}catch{}}
        public Task<string> Reply(string prompt,Action<string> delta,CancellationToken token){
            return Task.Run(delegate{
                using(var registration=token.Register(Dispose))
                using(var timer=new Timer(o=>Dispose(),null,50000,Timeout.Infinite)){
                    try{
                        warm.GetAwaiter().GetResult();
                        token.ThrowIfCancellationRequested();
                        var thread=Call("thread/start",new {model="gpt-6.3-astra",cwd=folder,ephemeral=true,
                            approvalPolicy="never",sandbox="read-only",
                            developerInstructions="これはたまの音声専用の会話です。外部操作、検索、ツール呼び出し、ファイル閲覧は禁止。相手への返事だけを自然な日本語で返してください。"});
                        var id=Str(Sub(thread,"thread"),"id");
                        if(String.IsNullOrEmpty(id))throw new IOException();
                        string turn=Str(Sub(Call("turn/start",new {threadId=id,effort="low",
                            input=new[]{new {type="text",text=prompt}}}),"turn"),"id");
                        var text=new StringBuilder();string last=null;
                        string ignore=null;
                        for(;;){
                            token.ThrowIfCancellationRequested();
                            var evt=Next();var data=Sub(evt,"params");
                            if(data==null||Str(data,"threadId")!=id)continue;
                            string kind=Str(evt,"method");
                            var item=Sub(data,"item");
                            if(kind=="item/started"&&Str(item,"phase")=="commentary")ignore=Str(item,"id");
                            if(kind=="item/agentMessage/delta"&&(ignore==null||Str(data,"itemId")!=ignore)){
                                var part=Str(data,"delta");
                                if(!String.IsNullOrEmpty(part)){text.Append(part);delta(part);}
                            }else if(kind=="item/completed"&&Str(item,"type")=="agentMessage"&&Str(item,"phase")!="commentary"){
                                last=Str(item,"text");
                            }else if(kind=="turn/completed"&&Str(Sub(data,"turn"),"id")==turn){
                                if(Str(Sub(data,"turn"),"status")!="completed")throw new IOException();
                                string result=String.IsNullOrWhiteSpace(last)?text.ToString():last;
                                if(String.IsNullOrWhiteSpace(result))throw new IOException();
                                try{Send(new {id=++serial,method="thread/unsubscribe",@params=new {threadId=id}});}catch{}
                                return result;
                            }
                        }
                    }catch{
                        Dispose();token.ThrowIfCancellationRequested();
                        throw new InvalidOperationException("Codex の通話に接続できませんでした。ログイン状態と利用枠を確認してください。");
                    }
                }
            },token);
        }
        public void Dispose(){
            lock(gate){
                if(closed)return;
                closed=true;
                if(job!=null){
                    try{if(!job.HasExited)job.Kill();}catch{}
                    var p=job;
                    Task.Run(delegate{try{p.WaitForExit(2000);p.Dispose();}catch{}Cleanup();});
                }else Cleanup();
            }
        }
    }
}
