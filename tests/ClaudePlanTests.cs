// Uses this test executable as the child process. No real inference or credentials.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace NagiDesk
{
    internal static class ClaudePlanTests
    {
        static readonly string Self = Assembly.GetExecutingAssembly().Location;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        const string Valid = "{\"loggedIn\":true,\"authMethod\":\"claude.ai\",\"apiProvider\":\"firstParty\",\"subscriptionType\":\"max\"}";
        const string Secret = "PRIVATE-CLI-DIAGNOSTIC";

        static void Check(bool ok, string test)
        {
            if (!ok) throw new Exception("ClaudePlan: " + test);
        }

        static string Call(string prompt, Attachment image = null, Action<string> delta = null,
            bool web = false, string folder = null, bool edit = false, int timeout = 10000, CancellationToken token = default(CancellationToken))
        {
            return ClaudePlan.Reply(Self, prompt, image, token, delta, web, folder, edit, timeout);
        }

        static void Reject(Action invoke, string reason)
        {
            try { invoke(); }
            catch (InvalidOperationException ex)
            {
                Check(!ex.Message.Contains(Secret) && ex.InnerException == null && ex.Message.Contains(reason), "sanitized " + reason);
                return;
            }
            throw new Exception("Expected failure: " + reason);
        }

        static void Main(string[] args)
        {
            if (args.Length != 0 && args[0] == "--restricted") { StandIn(args); return; }
            string work = Path.Combine(Path.GetTempPath(), "TamaPlanCheck-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string status = Path.Combine(work, "mock.json");
            try
            {
                foreach (var key in new[] { "ANTHROPIC_API_KEY", "ANTHROPIC_BASE_URL", "CLAUDE_CONFIG_DIR",
                    "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_OAUTH_TOKEN", "OPENAI_API_KEY" })
                    Environment.SetEnvironmentVariable(key, "mock");

                foreach (string invalid in new[] { "{}", "bad-json", Valid.Replace("true", "false"),
                    Valid.Replace("claude.ai", "api_key"), Valid.Replace("claude.ai", "oauth_token"),
                    Valid.Replace("firstParty", "bedrock"), Valid.Replace("\"max\"", "null"),
                    Valid.Replace("}", ",\"apiKeySource\":\"user\"}") })
                {
                    File.WriteAllText(status, invalid);
                    Reject(() => Call("never", folder: work), ClaudePlan.SignIn);
                }
                File.Delete(status);
                Check(!File.Exists(Path.Combine(work, "sent")), "refuse before sending");

                var fragments = new StringBuilder();
                Check(Call("声で\n相談", delta: t => fragments.Append(t)) == "返事だよ" &&
                    fragments.ToString() == "返事だよ", "UTF-8 and text deltas only");
                var image = new Attachment { Name = "private.JPEG", Data = Convert.ToBase64String(new byte[2097152]) };
                string temp = Call("image/jpeg", image);
                Check(!Directory.Exists(temp), "remove empty temp directory after image");
                image.Name = "private.png";
                Call("image/png", image, web: true);
                image.Data = image.Data.TrimEnd('=') + "a";
                Reject(() => Call("oversized", image), "画像");
                Reject(() => Call("text", new Attachment { Name = "file.txt", Data = "text" }), "画像");
                Reject(() => Call("sk-ant-123456789abcdefgh"), "認証情報");
                Reject(() => Call("edit", edit: true), "フォルダー");
                Check(Call("web", web: true, delta: t => Check(false, "provisional web text")) == "返事だよ", "web only");
                Check(Call("read", web: true, folder: work) == "返事だよ", "read only without web");
                Check(Call("edit", folder: work, edit: true) == "返事だよ", "staging edit");
                Check(Directory.Exists(work), "retains staging area");
                Reject(() => Call("rate"), ClaudePlan.LimitReached);
                foreach (string bad in new[] { "missing", "error", "failed", "malformed", "truncated", "exit", "explicit" })
                    Reject(() => Call(bad), "Claude");
                Reject(() => Call("sleep", timeout: 400), "時間内");
                using (var stop = new CancellationTokenSource())
                {
                    try { Call("cancel", delta: t => stop.Cancel(), token: stop.Token); throw new Exception("expected cancellation"); }
                    catch (OperationCanceledException) { Check(stop.IsCancellationRequested, "cancel during answer"); }
                }
                Console.WriteLine("ClaudePlanTests passed.");
            }
            finally
            {
                File.Delete(status);
                File.Delete(Path.Combine(work, "sent"));
                Directory.Delete(work, false);
            }
        }

        static void Send(object value) { Console.WriteLine(Json.Serialize(value)); }

        static void StandIn(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.InputEncoding = new UTF8Encoding(false);
            Func<string, bool> has = name => Array.IndexOf(args, name) >= 0;
            Func<string, string> option = name => has(name) ? args[Array.IndexOf(args, name) + 1] : null;
            foreach (string flag in new[] { "--safe-mode", "--strict-mcp-config", "--no-chrome", "--disable-slash-commands" })
                Check(has(flag), flag);
            foreach (var key in new[] { "ANTHROPIC_API_KEY", "ANTHROPIC_BASE_URL", "CLAUDE_CONFIG_DIR",
                "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_OAUTH_TOKEN", "OPENAI_API_KEY" })
                Check(Environment.GetEnvironmentVariable(key) == null, "environment");
            if (has("auth"))
            {
                Check(has("status") && has("--json") && Console.In.ReadToEnd() == "", "preflight");
                Console.WriteLine(File.Exists("mock.json") ? File.ReadAllText("mock.json") : Valid);
                return;
            }
            if (File.Exists("mock.json")) File.WriteAllText("sent", "unexpected");
            Check(has("-p") && has("--no-session-persistence") && option("--model") == "claude-opus-5-6", "model");
            Check(option("--input-format") == "stream-json" && option("--output-format") == "stream-json", "wire format");
            Check(option("--permission-prompts") == "none" && option("--disallowedTools").Contains("mcp__*"), "no prompts or MCP");
            var settings = Json.Deserialize<Map>(option("--settings"));
            var permissions = (Map)settings["permissions"];
            Check((bool)permissions["blockReadsOutsideWorkingDirectories"] &&
                (bool)permissions["blockWritesOutsideWorkingDirectories"], "working directory");
            string line = Console.ReadLine();
            Check(Console.ReadLine() == null && !line.Contains("private."), "one record, no file name");
            var root = Json.Deserialize<Map>(line);
            var message = (Map)root["message"];
            var blocks = (IList)message["content"];
            string prompt = (string)((Map)blocks[blocks.Count - 1])["text"];
            Check(!has(prompt) && (string)root["type"] == "user" && (string)message["role"] == "user", "stdin");
            string tools = prompt == "web" ? "WebSearch,WebFetch" : prompt == "read" ? "Read,Glob,Grep" :
                prompt == "edit" ? "Read,Glob,Grep,Edit,Write" : "";
            Check(option("--tools") == tools && option("--permission-mode") == (prompt == "edit" ? "acceptEdits" : "dontAsk"), "tools");
            string allowed = prompt == "web" ? tools : prompt == "edit" ? "Read(./**),Edit(./**)" :
                prompt == "read" ? "Read(./**)" : null;
            Check(option("--allowedTools") == allowed, "approval rules");
            string denied = option("--disallowedTools");
            Check(denied.Contains("WebSearch,WebFetch") == (prompt != "web") &&
                denied.Contains(",Edit,Write") == (prompt != "edit"), "separate web and file access");
            if (prompt.StartsWith("image/"))
            {
                var source = (Map)((Map)blocks[0])["source"];
                Check((string)source["media_type"] == prompt && (string)source["type"] == "base64" &&
                    Convert.FromBase64String((string)source["data"]).Length == 2097152, "image");
                Check(Directory.GetFiles(".").Length == 0, "no image written");
            }
            Console.Error.WriteLine(Secret);
            Send(new { type = "system", subtype = "init" });
            Send(new { type = "assistant", message = new { content = new[] { new { type = "text", text = Secret } } } });
            Action<string> fragment = value => Send(new { type = "stream_event",
                @event = new { type = "content_block_delta", delta = new { type = "text_delta", text = value } } });
            if (prompt == "声で\n相談" || prompt == "cancel" || prompt == "web")
            {
                Check(has("--include-partial-messages") == (prompt != "web"), "stream selection");
                Send(new { type = "stream_event", parent_tool_use_id = "x",
                    @event = new { type = "content_block_delta", delta = new { type = "text_delta", text = Secret } } });
                Send(new { type = "stream_event",
                    @event = new { type = "content_block_delta", delta = new { type = "thinking_delta", text = Secret } } });
                fragment("返事"); fragment("だよ");
            }
            switch (prompt)
            {
                case "sleep": case "cancel": Thread.Sleep(20000); return;
                case "missing": return;
                case "rate": Send(new { type = "assistant", error = "rate_limit" }); return;
                case "explicit": Send(new { type = "error", error = Secret }); break;
                case "malformed": Console.WriteLine("{" + Secret); return;
                case "failed": Send(new { type = "result", subtype = "error_during_execution", is_error = false, result = Secret }); return;
            }
            Send(new { type = "result", subtype = "success", is_error = prompt == "error",
                stop_reason = prompt == "truncated" ? "max_tokens" : "end_turn",
                result = prompt.StartsWith("image/") ? Environment.CurrentDirectory : prompt == "error" ? Secret : "返事だよ" });
            if (prompt == "exit") Environment.ExitCode = 1;
        }
    }
}
