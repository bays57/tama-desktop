using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace NagiDesk
{
    // The installed CLI handles sign-in. No tokens, API keys or account files are read by Tama.
    internal static class ClaudePlan
    {
        internal const string SignIn = "Claude Code に Claude の有料プランでログインしてください。API への切り替えは行いません。";
        internal const string LimitReached = "Claude の利用枠に達しました。時間をおいてからもう一度お試しください。";
        const string Missing = "Claude Code が見つかりません。Windows 版の公式 CLI をインストールしてください。";
        const string Failed = "Claude から返事を受け取れませんでした。Claude Code の更新と接続状況をご確認ください。";
        const string Timeout = "Claude の応答が時間内に届きませんでした。";
        const int MaxEncodedImage = ((2 * 1024 * 1024 + 2) / 3) * 4;
        const string Common = "--restricted --safe-mode --strict-mcp-config --no-chrome --disable-slash-commands ";
        const string Settings = "--settings \"{\\\"permissions\\\":{\\\"blockReadsOutsideWorkingDirectories\\\":true," +
            "\\\"blockWritesOutsideWorkingDirectories\\\":true},\\\"disableAllHooks\\\":true,\\\"autoMemoryEnabled\\\":false}\" ";
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        // Do not search the working directory or execute a script wrapper from PATH.
        static string Locate()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
            try
            {
                if (File.Exists(path) && FileVersionInfo.GetVersionInfo(path).ProductName == "Claude Code") return path;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return null;
        }

        public static bool Available { get { return Locate() != null; } }

        static ProcessStartInfo StartInfo(string program, string folder, string args)
        {
            var start = new ProcessStartInfo(program, Common + args) {
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8
            };
            // Identical environment for status and print. In particular do not inherit
            // provider switches, endpoint overrides, API keys, tokens or a custom config directory.
            var env = start.EnvironmentVariables;
            env.Clear();
            foreach (string name in new[] { "SystemRoot", "SystemDrive", "WINDIR", "ProgramFiles", "ProgramFiles(x86)",
                "ProgramData", "USERPROFILE", "USERNAME", "APPDATA", "LOCALAPPDATA", "PROCESSOR_ARCHITECTURE",
                "TEMP", "TMP", "ComSpec", "PATHEXT" })
            {
                string value = Environment.GetEnvironmentVariable(name);
                if (!String.IsNullOrEmpty(value)) env[name] = value;
            }
            env["PATH"] = Environment.SystemDirectory + ";" + env["SystemRoot"] + ";" + Path.Combine(env["ProgramFiles"], "Git", "cmd");
            env["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";
            env["CLAUDE_CODE_DISABLE_AUTO_MEMORY"] = "1";
            env["DISABLE_AUTOUPDATER"] = "1";
            return start;
        }

        static string Arguments(bool web, bool files, bool edit, bool stream)
        {
            const string search = "WebSearch,WebFetch";
            string tools = files ? "Read,Glob,Grep" + (edit ? ",Edit,Write" : "") : web ? search : "";
            // Read rules cover Glob/Grep, and Edit rules cover Write. Scope any
            // pre-approval to the staged copy. Web and file access never overlap.
            string allowed = files ? "Read(./**)" + (edit ? ",Edit(./**)" : "") : web ? search : "";
            string denied = "Bash,PowerShell,Agent,Task,Skill,NotebookEdit,mcp__*," +
                "Read(~/.claude/**),Edit(~/.claude/**),Read(~/.claude.json),Edit(~/.claude.json)";
            if (!web) denied += "," + search;
            if (!files) denied += ",Read,Glob,Grep";
            if (!edit) denied += ",Edit,Write";
            return "-p --model " + Brain.Opus56 + " --input-format stream-json --output-format stream-json --verbose " +
                "--no-session-persistence --permission-prompts none --permission-mode " + (edit ? "acceptEdits " : "dontAsk ") +
                Settings + "--tools \"" + tools + "\" " +
                (allowed == "" ? "" : "--allowedTools \"" + allowed + "\" ") +
                "--disallowedTools \"" + denied + "\" " +
                (stream ? "--include-partial-messages " : "");
        }

        // The complete user turn, including a possible screenshot, is a single UTF-8 stdin record.
        static string Input(string prompt, Attachment picture)
        {
            if (String.IsNullOrWhiteSpace(prompt) || Attachment.ContainsCredentials(prompt))
                throw new InvalidOperationException("送信する文と資料に認証情報が含まれていないか確認してください。");
            object text = new { type = "text", text = prompt };
            object[] blocks = { text };
            if (picture != null)
            {
                if (!Brain.IsImage(picture.Name) || String.IsNullOrEmpty(picture.Data) || picture.Data.Length > MaxEncodedImage ||
                    (picture.Data.Length == MaxEncodedImage && !picture.Data.EndsWith("=", StringComparison.Ordinal)))
                    throw new InvalidOperationException("画像は 2 MiB 以内の PNG または JPEG を選んでください。");
                string mime = picture.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
                blocks = new object[] {
                    new { type = "image", source = new { type = "base64", media_type = mime, data = picture.Data } }, text
                };
            }
            var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            return json.Serialize(new { type = "user", message = new { role = "user", content = blocks },
                parent_tool_use_id = (string)null, session_id = "" }) + "\n";
        }

        static object Field(Map data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) ? value : null;
        }

        static bool IsPlan(string status)
        {
            var data = new JavaScriptSerializer().Deserialize<Map>(status);
            if (!Object.Equals(Field(data, "loggedIn"), true) || Field(data, "authMethod") as string != "claude.ai" ||
                Field(data, "apiProvider") as string != "firstParty" || Field(data, "apiKeySource") != null) return false;
            switch (Field(data, "subscriptionType") as string)
            {
                case "pro": case "max": case "ultra": case "team": case "enterprise": return true;
                default: return false;
            }
        }

        // Only fixed, application-owned error messages may escape the process boundary.
        sealed class Failure : Exception { public Failure(string message) : base(message) { } }

        static string ErrorFor(string detail)
        {
            string text = (detail ?? "").ToLowerInvariant();
            if (text.Contains("rate_limit") || text.Contains("rate limit") || text.Contains("usage limit") ||
                text.Contains("hit your limit")) return LimitReached;
            if (text.Contains("authentication_failed") || text.Contains("not logged in") || text.Contains("unauthorized")) return SignIn;
            return Failed;
        }

        static string ReadAnswer(StreamReader reader, Action<string> delta, CancellationToken token)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            string line, answer = null;
            while ((line = reader.ReadLine()) != null)
            {
                token.ThrowIfCancellationRequested();
                if (String.IsNullOrWhiteSpace(line)) continue;
                var data = json.Deserialize<Map>(line);
                if (Field(data, "parent_tool_use_id") != null) continue;
                switch (Field(data, "type") as string)
                {
                    case "stream_event":
                        if (delta == null || answer != null) break;
                        var item = Field(data, "event") as Map;
                        var part = Field(item, "delta") as Map;
                        string value = Field(part, "text") as string;
                        if (Field(item, "type") as string == "content_block_delta" && Field(part, "type") as string == "text_delta" &&
                            !String.IsNullOrEmpty(value)) delta(value);
                        break;
                    case "assistant":
                        var error = Field(data, "error") as string;
                        if (!String.IsNullOrEmpty(error)) throw new Failure(ErrorFor(error));
                        break;
                    case "error":
                        throw new Failure(ErrorFor(Field(data, "error") as string));
                    case "result":
                        string result = Field(data, "result") as string;
                        if (Field(data, "subtype") as string != "success" || !Object.Equals(Field(data, "is_error"), false))
                            throw new Failure(ErrorFor(result));
                        string stop = Field(data, "stop_reason") as string;
                        if (answer != null || String.IsNullOrWhiteSpace(result) ||
                            (stop != null && stop != "end_turn" && stop != "stop_sequence")) throw new Failure(Failed);
                        answer = result;
                        break;
                }
            }
            if (answer == null) throw new Failure(Failed);
            return answer;
        }

        static void Stop(Process job)
        {
            try { if (!job.HasExited) job.Kill(); } catch { }
        }

        static string Run(ProcessStartInfo start, string input, Action<string> delta, CancellationToken token, int timeout)
        {
            bool auth = input == null;
            token.ThrowIfCancellationRequested();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var job = new Process { StartInfo = start })
            {
                deadline.CancelAfter(timeout);
                try
                {
                    job.Start();
                    using (deadline.Token.Register(() => Stop(job)))
                    {
                        // Drain both pipes while writing a potentially large image. Never log stderr.
                        job.BeginErrorReadLine();
                        var write = Task.Run(delegate {
                            try
                            {
                                if (!auth)
                                {
                                    byte[] bytes = Utf8.GetBytes(input);
                                    job.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                                }
                            }
                            catch (IOException) { }
                            finally { job.StandardInput.Close(); }
                        });
                        string output;
                        try
                        {
                            output = auth ? job.StandardOutput.ReadToEnd() : ReadAnswer(job.StandardOutput, delta, deadline.Token);
                        }
                        // A bad event can arrive while the input pipe is still full.
                        catch { Stop(job); throw; }
                        finally { write.GetAwaiter().GetResult(); }
                        job.WaitForExit();
                        deadline.Token.ThrowIfCancellationRequested();
                        if (auth && (job.ExitCode != 0 || !IsPlan(output))) throw new Failure(SignIn);
                        if (job.ExitCode != 0) throw new Failure(Failed);
                        return auth ? null : output;
                    }
                }
                catch (Exception ex)
                {
                    Stop(job);
                    try { job.WaitForExit(1500); } catch { }
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException(deadline.IsCancellationRequested ? Timeout :
                        ex is Failure ? ex.Message : auth ? SignIn : Failed);
                }
            }
        }

        internal static void RequirePlan(string folder, CancellationToken token)
        {
            RequirePlan(Locate(), folder, token);
        }

        static void RequirePlan(string program, string folder, CancellationToken token)
        {
            if (program == null) throw new InvalidOperationException(Missing);
            Run(StartInfo(program, folder, "auth status --json"), null, null, token, 12000);
        }

        public static Task<string> ReplyAsync(string prompt, Attachment picture, CancellationToken token,
            Action<string> delta = null, bool web = false, string folder = null, bool edit = false)
        {
            return Task.Run(() => Reply(Locate(), prompt, picture, token, delta, web, folder, edit), token);
        }

        // An explicit executable lets the offline tests exercise the pipes using a stand-in process.
        internal static string Reply(string program, string prompt, Attachment picture, CancellationToken token,
            Action<string> delta, bool web, string folder, bool edit, int timeout = 120000)
        {
            token.ThrowIfCancellationRequested();
            bool files = folder != null;
            if (files || picture != null) web = false;
            if (!files) folder = Path.Combine(Path.GetTempPath(), "TamaClaude-" + Guid.NewGuid().ToString("N"));
            try
            {
                if ((edit && !files) || (files && (folder.Length < 4 || folder[1] != ':' || folder[2] != '\\' ||
                    !Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)))
                    throw new InvalidOperationException("作業用フォルダーを確認してください。");
                string input = Input(prompt, picture);
                if (!files) Directory.CreateDirectory(folder);
                RequirePlan(program, folder, token);
                // Tool runs may contain provisional text. Only speak their final result.
                if (files || web) delta = null;
                return Run(StartInfo(program, folder, Arguments(web, files, edit, delta != null)), input, delta, token, timeout);
            }
            catch (InvalidOperationException) { throw; }
            catch (Exception) { token.ThrowIfCancellationRequested(); throw new InvalidOperationException(Failed); }
            finally
            {
                if (!files) try { Directory.Delete(folder, false); } catch { }
            }
        }
    }
}
