using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace NagiDesk
{
    // One opt-in call, one private stdio app-server. Media stays on the WebRTC
    // peer. The CLI authenticates the call and publishes its answer and captions.
    internal sealed partial class CodexRtcAgent : IDisposable
    {
        const string Flags = "app-server --stdio --log-dir logs -c model_provider=openai -c history.persistence=none " +
            "-c sandbox_mode=read-only -c approval_policy=never -c web_search=disabled -c mcp_servers={} " +
            "-c analytics.enabled=false --disable shell_tool --disable unified_exec --disable hooks " +
            "--disable plugins --disable apps --disable computer_use --disable browser_use --disable in_app_browser " +
            "--disable multi_agent --disable view_image --disable image_generation --disable memories " +
            "--disable skill_mcp_dependency_install --disable shell_snapshot --disable sleep_tool";
        static readonly HashSet<string> WindowsEnvironment = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "SystemRoot","windir","SystemDrive","ComSpec","Path","PATHEXT","ProgramFiles","ProgramFiles(x86)",
            "ProgramData","USERPROFILE","HOMEDRIVE","HOMEPATH","APPDATA","LOCALAPPDATA","TEMP","TMP",
            "PROCESSOR_ARCHITECTURE","NUMBER_OF_PROCESSORS","USERNAME","USERDOMAIN"
        };
        readonly Action<string,string> events;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly Stopwatch clock = new Stopwatch();
        Process server;
        StreamWriter writer;
        Task<string> pending;
        string threadId;
        int started, disposed;
        bool requested, answered;

        public CodexRtcAgent(Action<string,string> events)
        {
            if (events == null) throw new ArgumentNullException("events");
            this.events = events;
        }

        // Callbacks are on a worker thread. input/output are deltas, user/assistant
        // are the full, finalized texts of the corresponding transcript segments.
        public void Start(string sdpOffer, DirectSession instructions)
        {
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            Task.Run(() => Run(sdpOffer, instructions));
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) stop.Cancel();
        }

        void Post(string type, string text)
        {
            if (!stop.IsCancellationRequested) events(type, text);
        }

        static object Get(Map obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key, out value) ? value : null;
        }
        static Map Child(Map obj, string key) { return Get(obj,key) as Map; }
        static string Str(Map obj, string key) { return Get(obj,key) as string; }

        // Never present raw server diagnostics, account metadata or SDP to the UI.
        sealed class CallFailure : Exception { public CallFailure(string message) : base(message) {} }
        static CallFailure Failure(string reason)
        {
            string text = (reason ?? "").ToLowerInvariant();
            if (text.Contains("quota") || text.Contains("429") || text.Contains("limit"))
                return new CallFailure("ChatGPT の音声利用枠を確認し、時間をおいてお試しください。");
            if (text.Contains("401") || text.Contains("auth") || text.Contains("api key"))
                return new CallFailure("Codex の ChatGPT ログインを確認してください。API キーへの切り替えは行いません。");
            if (text.Contains("403") || text.Contains("forbidden") || text.Contains("not eligible"))
                return new CallFailure("このアカウントで Codex の音声通話が使えるか確認してください。");
            if (text.Contains("invalid") || text.Contains("sdp") || text.Contains("experimental") || text.Contains("method"))
                return new CallFailure("Codex が音声接続を受け付けませんでした。アプリの更新と音声通話の利用可否を確認してください。");
            return new CallFailure("Codex の音声通話に接続できません。ログイン状態と通信を確認してください。");
        }

        void Send(object request)
        {
            writer.WriteLine(json.Serialize(request));
        }

        Map Read(long deadline, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (pending == null) pending = server.StandardOutput.ReadLineAsync();
            long left = deadline - clock.ElapsedMilliseconds;
            if (left <= 0 || !pending.Wait((int)left, token)) throw new TimeoutException();
            string line = pending.GetAwaiter().GetResult();
            pending = null;
            if (line == null) throw new EndOfStreamException();
            return json.Deserialize<Map>(line);
        }

        // Reject every server request, including approvals, tools and user input.
        Map Receive(long deadline)
        {
            for (;;)
            {
                var packet = Read(deadline, stop.Token);
                if (Get(packet,"id") == null || Str(packet,"method") == null) return packet;
                Send(new { id = packet["id"], error = new { code = -32601, message = "No client operations allowed" } });
            }
        }

        Map Request(int id, string method, object parameters)
        {
            stop.Token.ThrowIfCancellationRequested();
            Send(new { id, method, @params = parameters });
            for (;;)
            {
                var packet = Receive(30000);
                if (!Object.Equals(Get(packet,"id"), id)) continue;
                var error = Child(packet,"error");
                if (error != null) throw Failure(Str(error,"message"));
                return Child(packet,"result");
            }
        }

        static bool Eligible(Map account)
        {
            // Do not accidentally switch to API-key billing or a metered workspace.
            string plan = Str(account,"planType");
            return Str(account,"type") == "chatgpt" &&
                (plan == "plus" || plan == "pro" || plan == "prolite" || plan == "promax");
        }

        void ConnectAccount(string folder)
        {
            try
            {
                server = CodexChat.Launch(Flags, folder, delegate(ProcessStartInfo psi) {
                    var remove = new List<string>();
                    foreach (string name in psi.EnvironmentVariables.Keys)
                        if (!WindowsEnvironment.Contains(name)) remove.Add(name);
                    foreach (string name in remove) psi.EnvironmentVariables.Remove(name);
                });
            }
            catch (InvalidOperationException ex) { throw new CallFailure(ex.Message); }
            server.BeginErrorReadLine();
            writer = new StreamWriter(server.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
            Request(1, "initialize", new {
                clientInfo = new { name = "tama_desktop", title = "Tama", version = "1.10.10" },
                capabilities = new { experimentalApi = true }
            });
            Send(new { method = "initialized" });
            if (!Eligible(Child(Request(2, "account/read", new { refreshToken = false }),"account")))
                throw new CallFailure("Codex に個人の ChatGPT Plus または Pro でログインしてください。");
        }

        void Open(string folder, string offer, DirectSession instructions)
        {
            ConnectAccount(folder);
            var ready = Request(3, "thread/start", instructions.ThreadOptions(folder));
            var thread = Child(ready,"thread");
            var sandbox = Child(ready,"sandbox");
            threadId = Str(thread,"id");
            var turns = Get(thread,"turns") as System.Collections.ICollection;
            if (String.IsNullOrEmpty(threadId) || !Object.Equals(Get(thread,"ephemeral"), true) ||
                Str(ready,"modelProvider") != "openai" || Str(ready,"approvalPolicy") != "never" ||
                Str(sandbox,"type") != "readOnly" || Object.Equals(Get(sandbox,"networkAccess"), true) ||
                turns == null || turns.Count != 0 || Get(thread,"attachedToThreadId") != null)
                throw new CallFailure("通話専用の一時スレッドを確認できなかったため、開始を中止しました。");

            // No default transport fallback. Direct WebSocket uses API-key auth.
            stop.Token.ThrowIfCancellationRequested();
            requested = true;
            Send(new { id = 4, method = "thread/realtime/start", @params = instructions.AudioOptions(threadId,offer) });
        }

        bool Handle(Map packet)
        {
            if (Object.Equals(Get(packet,"id"),4) && Child(packet,"error") != null)
                throw Failure(Str(Child(packet,"error"),"message"));
            var p = Child(packet,"params");
            if (Str(p,"threadId") != threadId) return true;
            switch (Str(packet,"method"))
            {
                case "thread/realtime/sdp":
                    if (answered) break;
                    string answer = Str(p,"sdp");
                    if (String.IsNullOrEmpty(answer) || !answer.StartsWith("v=0",StringComparison.Ordinal) ||
                        !answer.Contains("m=audio ") || !answer.Contains("m=application "))
                        throw Failure("sdp");
                    answered = true;
                    Post("sdp",answer);
                    break;
                case "thread/realtime/transcript/delta":
                case "thread/realtime/transcript/done":
                    bool final = Str(packet,"method") == "thread/realtime/transcript/done";
                    string role = Str(p,"role"), text = Str(p,final ? "text" : "delta");
                    if (!String.IsNullOrEmpty(text) && (role == "user" || role == "assistant"))
                        Post(final ? role : (role == "user" ? "input" : "output"),text);
                    break;
                case "thread/realtime/error": throw Failure(Str(p,"message"));
                case "error": throw Failure(Str(Child(p,"error"),"message"));
                case "thread/realtime/closed":
                    requested = false;
                    if (!answered) throw Failure(null);
                    Post("end","Codex の音声通話が終了しました。");
                    return false;
            }
            return true;
        }

        void Run(string offer, DirectSession instructions)
        {
            string folder = Path.Combine(Path.GetTempPath(), "NagiRtc-" + Guid.NewGuid().ToString("N"));
            clock.Start();
            try
            {
                stop.Token.ThrowIfCancellationRequested();
                if (!CodexChat.Available) throw new CallFailure("Codex デスクトップアプリを確認してください。");
                if (String.IsNullOrEmpty(offer) || !offer.StartsWith("v=0",StringComparison.Ordinal) ||
                    !offer.Contains("m=audio ") || !offer.Contains("m=application ")) throw Failure("sdp");
                if (instructions == null || !instructions.SafeToSend())
                    throw new CallFailure("通話用のメモや履歴に API キーらしき文字列があります。");
                Directory.CreateDirectory(folder);
                Open(folder,offer,instructions);
                // An empty RPC result or realtime/started alone is not an SDP answer.
                while (Handle(Receive(answered ? 1800000L : 30000L))) {}
            }
            catch (OperationCanceledException) {}
            catch (TimeoutException)
            {
                if (answered) Post("end","通話開始から 30 分経ったため終了しました。");
                else Post("error","Codex の音声接続がタイムアウトしました。通信を確認してください。");
            }
            catch (CallFailure ex) { Post("error",ex.Message); }
            catch (Exception) { Post("error",answered ? "Codex との音声接続が切れました。" : "Codex の音声通話を開始できませんでした。"); }
            finally
            {
                CloseServer();
                // Only this freshly created private folder can be removed.
                try { if (Directory.Exists(folder)) Directory.Delete(folder,true); } catch {}
            }
        }

        // Cleanup stays on the worker so a stop click never blocks the UI.
        void CloseServer()
        {
            if (server == null) return;
            if (requested)
            {
                try {
                    Send(new { id = 5, method = "thread/realtime/stop", @params = new { threadId } });
                    long until = clock.ElapsedMilliseconds + 1500;
                    while (!Object.Equals(Get(Read(until,CancellationToken.None),"id"),5)) {}
                } catch {}
            }
            try { server.StandardInput.Close(); } catch {}
            try { if (!server.WaitForExit(1600)) { server.Kill(); server.WaitForExit(1200); } } catch {}
            server.Dispose();
        }
    }
}
