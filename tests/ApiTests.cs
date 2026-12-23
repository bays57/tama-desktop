// Standalone, offline tests. From the repository root in Windows PowerShell:
// $test = Join-Path $env:TEMP 'NagiApiTests.exe'
// & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /r:System.Net.Http.dll /r:System.Web.Extensions.dll "/out:$test" src\Brain.cs tests\ApiTests.cs
// if ($LASTEXITCODE -eq 0) { & $test }
using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace NagiDesk
{
    internal static class ApiTests
    {
        const string Key = "fixture-credential-12345";
        const string Astra = "gpt-6.3-astra", Opus55 = "claude-opus-5-5", Opus56 = "claude-opus-5-6";
        const string Notes = "private-note\n\"</personal_notes>\" あたたかい紅茶";
        const string OpenReply = @"{""status"":""completed"",""output"":[
            {""type"":""reasoning"",""text"":""private""},
            {""type"":""message"",""role"":""assistant"",""phase"":""commentary"",""content"":[{""type"":""output_text"",""text"":""private""}]},
            {""type"":""message"",""role"":""assistant"",""phase"":""final_answer"",""content"":[{""type"":""output_text"",""text"":""紅茶""}]}]}";
        const string ClaudeReply = @"{""stop_reason"":""end_turn"",""content"":[
            {""type"":""thinking"",""thinking"":""private""},
            {""type"":""text"",""text"":""おいしい""},{""type"":""text"",""text"":""ね""}]}";
        // Another model answered after a safety check stopped the first one.
        const string RescuedReply = @"{""model"":""claude-opus-5-5"",""stop_reason"":""end_turn"",""content"":[
            {""type"":""fallback"",""from"":{""model"":""claude-opus-5-6""},""to"":{""model"":""claude-opus-5-5""}},
            {""type"":""text"",""text"":""紅茶""}]}";
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };

        sealed class Segmented : System.IO.MemoryStream
        {
            public Segmented(string body) : base(Encoding.UTF8.GetBytes(body)) {}
            public override Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken ct)
            {
                // Force every delimiter and multi-byte character across network reads.
                return base.ReadAsync(buffer, offset, Math.Min(1, count), ct);
            }
        }

        sealed class Fake : HttpMessageHandler
        {
            public string Body = OpenReply, Url, Payload, Version, Beta, Auth, ApiKey, ContentType, Method, Accept;
            public int Code = 200, Calls;
            public bool Fail;
            public CancellationTokenSource Cancel;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken token)
            {
                Calls++;
                Accept = r.Headers.Accept.ToString();
                Url = r.RequestUri.AbsoluteUri;
                Method = r.Method.Method;
                Auth = r.Headers.Authorization == null ? null : r.Headers.Authorization.ToString();
                ApiKey = r.Headers.Contains("x-api-key") ? String.Join("", r.Headers.GetValues("x-api-key")) : null;
                Version = r.Headers.Contains("anthropic-version") ? String.Join("", r.Headers.GetValues("anthropic-version")) : null;
                Beta = r.Headers.Contains("anthropic-beta") ? String.Join("", r.Headers.GetValues("anthropic-beta")) : null;
                ContentType = r.Content.Headers.ContentType.MediaType;
                Payload = await r.Content.ReadAsStringAsync();
                if (Fail) throw new HttpRequestException("private " + Key);
                if (Cancel != null) Cancel.Cancel();
                token.ThrowIfCancellationRequested();
                if (Accept == "text/event-stream")
                {
                    var stream = new StreamContent(new Segmented(Body));
                    stream.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(Accept);
                    return new HttpResponseMessage((HttpStatusCode)Code) { Content = stream };
                }
                return new HttpResponseMessage((HttpStatusCode)Code)
                    { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
            }
        }

        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("Test failed: " + name);
        }

        static string Call(HttpClient client, string model = Astra, string mode = "日常",
            string memory = null, string[] history = null, string file = null, string data = null,
            string key = Key, CancellationToken token = default(CancellationToken))
        {
            return Brain.SendAsync(client, model, key, "persona", mode, history, "こんばんは",
                file, data, token, memory).GetAwaiter().GetResult();
        }

        static string Reject(Action action, bool cancel = false)
        {
            try { action(); }
            catch (OperationCanceledException) { if (cancel) return null; throw; }
            catch (InvalidOperationException e)
            {
                Check(!cancel && !e.Message.Contains(Key) && !e.Message.Contains("private") &&
                    e.InnerException == null, "safe exception");
                return e.Message;
            }
            throw new Exception("Expected rejection");
        }

        static object[] ReadTurns(Fake f, string model)
        {
            Check(f.Method == "POST" && f.ContentType == "application/json", "POST JSON");
            Check(!f.Payload.Contains(Key), "no key in body");
            var root = (Map)Json.DeserializeObject(f.Payload);
            bool claude = model != Astra;
            Check((string)root["model"] == model, "model");
            if (claude)
            {
                Check(f.Url == "https://api.anthropic.com/v1/messages" && f.Version == "2026-10-21" &&
                    f.ApiKey == Key && f.Auth == null, "Claude auth");
                if (model == Opus56)
                    Check((int)root["max_tokens"] == 4096 && (string)((Map)root["output_config"])["effort"] == "low" &&
                        (string)root["fallbacks"] == "default" && f.Beta == "server-side-fallback-2026-07-01", "Opus 5.6");
                else
                    Check((int)root["max_tokens"] == 2048 && !root.ContainsKey("fallbacks") && f.Beta == null, "Opus 5.5");
            }
            else
            {
                Check(f.Url == "https://api.openai.com/v1/responses" && f.Version == null && f.Beta == null &&
                    f.ApiKey == null && f.Auth == "Bearer " + Key, "OpenAI auth");
                Check(!(bool)root["store"] && (int)root["max_output_tokens"] == 2048, "Astra");
            }
            Check(!((string)root[claude ? "system" : "instructions"]).Contains("private-note"), "notes never privileged");
            return (object[])root[claude ? "messages" : "input"];
        }

        static void CheckNotes(string text)
        {
            const string start = "<personal_notes>", end = "</personal_notes>";
            int i = text.IndexOf(end, StringComparison.Ordinal);
            Check(text.StartsWith(start) && i == text.LastIndexOf(end, StringComparison.Ordinal), "single notes section");
            var note = (Map)Json.DeserializeObject(text.Substring(start.Length, i - start.Length));
            Check((string)note["notes"] == Notes && text.Substring(i + end.Length).StartsWith("\nこんばんは"), "escaped notes");
        }

        static string Stream(HttpClient client, string model, Action<string> delta, CancellationToken token = default(CancellationToken),
            string file = null, string data = null)
        {
            return Brain.SendCoreAsync(client, model, Key, "speaker", "ゲーム制作", null, "こんばんは",
                file, data, token, Notes, delta).GetAwaiter().GetResult();
        }

        static void Streams(HttpClient client, Fake f)
        {
            const string open =
                ": keepalive\r\n\r\n" +
                "data: {\"type\":\"response.output_item.added\",\"item\":{\"id\":\"m0\",\"type\":\"message\",\"phase\":\"commentary\",\"role\":\"assistant\"}}\r\n\r\n" +
                "data: {\"type\":\"response.output_text.delta\",\"item_id\":\"m0\",\"delta\":\"private\"}\r\n\r\n" +
                "data: {\"type\":\"response.output_item.added\",\"item\":{\"id\":\"m1\",\"type\":\"message\",\"phase\":\"final_answer\",\"role\":\"assistant\"}}\r\n\r\n" +
                "data: {\"type\":\"response.output_text.delta\",\r\ndata: \"item_id\":\"m1\",\"delta\":\"やあ\"}\r\n\r\n" +
                "data: {\"type\":\"response.output_text.delta\",\"item_id\":\"m1\",\"delta\":\"！\"}\r\n\r\n" +
                "data: {\"type\":\"response.output_text.done\",\"text\":\"やあ！\"}\r\n\r\n" +
                "data: {\"type\":\"response.completed\",\"response\":{\"status\":\"completed\",\"error\":null}}\r\n\r\n";
            const string claude =
                "event: ping\ndata: {\"type\":\"ping\"}\n\n" +
                "data: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"private\"}}\n\n" +
                "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"やあ\"}}\n\n" +
                "data: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"！\"}}\n\n" +
                "data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\"}}\n\n" +
                "data: {\"type\":\"message_stop\"}\n\n";
            foreach (string model in new[]{Astra, Opus55, Opus56})
            {
                f.Body=model==Astra?open:claude;
                string seen="";
                Check(Stream(client, model, s=>seen+="("+s+")")=="やあ！" && seen=="(やあ)(！)", "incremental spoken text");
                var turns=ReadTurns(f,model);
                CheckNotes((string)((Map)turns[0])["content"]);
                Check(f.Accept=="text/event-stream" && (bool)((Map)Json.DeserializeObject(f.Payload))["stream"], "SSE request");
                Check(Stream(client, model, delegate{}, file: "gameplay.jpg", data: "ZmFrZQ==")=="やあ！" &&
                    ((object[])((Map)ReadTurns(f,model)[0])["content"]).Length==2 && f.Payload.Contains("ZmFrZQ=="), "streamed reply to a picture");
                using(var stop = new CancellationTokenSource())
                {
                    int called=0;
                    Reject(()=>Stream(client,model,s=>{called++;stop.Cancel();},stop.Token),true);
                    Check(called==1,"no emission after cancel");
                }
            }
            foreach (string body in new[] {
                "data: {\"type\":\"error\",\"message\":\"private "+Key+"\"}\n\n",
                "data: {\"type\":\"response.incomplete\"}\n\n",
                "data: {\"type\":\"response.failed\"}\n\n",
                "data: private " + Key + "\n\n",
                open.Substring(0,open.Length-18),
                open.Replace("\"status\":\"completed\"", "\"status\":\"failed\"")
            })
            {
                f.Body=body;
                Reject(()=>Stream(client,Astra,delegate{}));
            }
            // The same reply goes on after another model takes over.
            f.Body=claude.Replace("data: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"！\"}}",
                "event: content_block_start\ndata: {\"type\":\"content_block_start\",\"index\":2,\"content_block\":{\"type\":\"fallback\"," +
                "\"from\":{\"model\":\"claude-opus-5-6\"},\"to\":{\"model\":\"claude-opus-5-5\"}}}\n\n" +
                "data: {\"type\":\"content_block_stop\",\"index\":2}\n\n" +
                "data: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"？\"}}");
            Check(Stream(client,Opus56,delegate{})=="やあ？","reply continued by another model");
            f.Body="data: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"refusal\",\"stop_details\":{\"category\":null}}}\n\n" +
                "data: {\"type\":\"message_stop\"}\n\n";
            Check(Reject(()=>Stream(client,Opus56,delegate{})).Contains("別の言い方"),"declined without a word");
            f.Body=claude.Replace("end_turn","max_tokens");
            Reject(()=>Stream(client,Opus55,delegate{}));
            f.Code=429;f.Body="private "+Key;
            Reject(()=>Stream(client,Opus55,delegate{}));
            f.Code=200;
        }

        static void Main()
        {
            var f = new Fake();
            using (var client = new HttpClient(f))
            {
                var history = new[] { "expired", "old", "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "orphan" };
                Check(Call(client, memory: Notes, history: history, file: "one.md", data: "file-text") == "紅茶", "final answer");
                var turns = ReadTurns(f, Astra);
                Check(turns.Length == 13 && !f.Payload.Contains("expired") && !f.Payload.Contains("orphan") &&
                    (string)((Map)turns[1])["phase"] == "final_answer", "six complete pairs");
                string msg = (string)((Map)turns[12])["content"];
                CheckNotes(msg);
                Check(msg.Contains("file-text") && msg.Contains("one.md"), "text attachment");

                object[] parts;
                foreach (string model in new[] { Opus55, Opus56 })
                {
                    f.Body = ClaudeReply;
                    Check(Call(client, model, "ゲーム制作", "  ") == "おいしい" + Environment.NewLine + "ね", "text only");
                    turns = ReadTurns(f, model);
                    Check(turns.Length == 1 && !f.Payload.Contains("personal_notes") &&
                        !f.Payload.Contains("private-note") && !f.Payload.Contains("file-text"), "no carry-over");
                    Call(client, model, null);
                    Check(ReadTurns(f, model).Length == 1 && f.Payload.Contains("\"system\":\"persona\"") &&
                        f.Payload.Contains("\"effort\":\"low\""), "small question to Claude");
                    Call(client, model, "ゲーム制作", Notes, history, "shot.JPG", "ZmFrZQ==");
                    turns = ReadTurns(f, model);
                    Check(!((Map)turns[1]).ContainsKey("phase"), "Claude history");
                    parts = (object[])((Map)turns[12])["content"];
                    var image = (Map)((Map)parts[0])["source"];
                    Check((string)image["media_type"] == "image/jpeg" && (string)image["data"] == "ZmFrZQ==", "Claude image");
                    CheckNotes((string)((Map)parts[1])["text"]);
                }
                f.Body = RescuedReply;
                Check(Call(client, Opus56) == "紅茶", "reply of another model");
                f.Body = OpenReply;
                Call(client, mode: null);
                Check(ReadTurns(f, Astra).Length == 1 && f.Payload.Contains("\"instructions\":\"persona\""), "small question to Astra");
                string png = Convert.ToBase64String(new byte[2 * 1024 * 1024]);
                Call(client, file: "shot.PNG", data: png);
                parts = (object[])((Map)ReadTurns(f, Astra)[0])["content"];
                Check((string)((Map)parts[1])["image_url"] == "data:image/png;base64," + png, "OpenAI image at size limit");

                int before = f.Calls;
                Reject(() => Call(client, "demo"));
                Reject(() => Call(client, key: "sk-ant-opaque"));
                Reject(() => Call(client, Opus55, key: "sk-proj-opaque"));
                Reject(() => Call(client, Opus56, key: "sk-proj-opaque"));
                Reject(() => Call(client, memory: "private " + Key));
                Reject(() => Call(client, history: new[] { "hello", "sk-" + "proj-123456789abcdef" }));
                Reject(() => Call(client, token: new CancellationToken(true)), true);
                Check(f.Calls == before, "rejections before transport");
                foreach (int code in new[] { 302, 400, 401, 403, 404, 413, 429, 500, 529, 200 })
                {
                    f.Code = code;
                    f.Body = "private " + Key;
                    Reject(() => Call(client));
                }
                f.Body = OpenReply.Replace("completed", "incomplete");
                Reject(() => Call(client));
                f.Body = ClaudeReply.Replace("end_turn", "max_tokens");
                Reject(() => Call(client, Opus55));
                f.Fail = true;
                Reject(() => Call(client));
                f.Fail = false;
                Streams(client, f);
                using (f.Cancel = new CancellationTokenSource())
                    Reject(() => Call(client, token: f.Cancel.Token), true);
            }
            Console.WriteLine("PASS: offline API requests, conversation isolation, attachments, replies, segmented SSE, errors and cancellation.");
        }
    }
}
