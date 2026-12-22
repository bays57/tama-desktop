using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace NagiDesk
{
    internal sealed class VoiceChoice
    {
        public string Id, Name, Description, Accent;
        public Uri Preview;
    }

    internal sealed class CodexVoices
    {
        public string Selected;
        public VoiceChoice[] Options;

        public static Task<CodexVoices> ReadAsync()
        {
            return Task.Run(() => CodexRtcAgent.VoiceSettings(false, null, null));
        }

        // A separate, explicit account-wide action. Never invoked by starting a call.
        public static Task<CodexVoices> ChangeAsync(string expectedCurrent, string target)
        {
            return Task.Run(() => CodexRtcAgent.VoiceSettings(true, expectedCurrent, target));
        }
    }

    internal sealed partial class CodexRtcAgent
    {
        static readonly object VoiceGate = new object();
        const string NotVerified = "声の保存結果を確認できませんでした。再度一覧を開き、現在の声を確認してください。";
        sealed class SettingsFailure : InvalidOperationException
        {
            public SettingsFailure(string message) : base(message) {}
        }

        // Same signed-in-only stdio initialization as a call, but no thread,
        // realtime session, microphone, API key, provider fallback or model turn.
        internal static CodexVoices VoiceSettings(bool change, string expected, string target)
        {
            lock (VoiceGate)
            using (var agent = new CodexRtcAgent(delegate {}))
            {
                string folder = Path.Combine(Path.GetTempPath(), "NagiVoices-" + Guid.NewGuid().ToString("N"));
                bool created = false, writeAttempted = false;
                try
                {
                    if (!CodexChat.Available) throw new SettingsFailure("Codex デスクトップアプリを確認してください。");
                    Directory.CreateDirectory(folder);
                    created = true;
                    agent.clock.Start();
                    agent.ConnectAccount(folder);
                    int sequence = 2;
                    return ApplySettings(delegate(string method, object args) {
                        if (method == "account/voiceSettings/write") writeAttempted = true;
                        return agent.Request(++sequence, method, args);
                    }, change, expected, target);
                }
                catch (SettingsFailure) { throw; }
                catch (Exception)
                {
                    throw new InvalidOperationException(writeAttempted ? NotVerified :
                        "声の一覧を取得できません。Codex の更新、個人の ChatGPT Plus・Pro でのログイン、通信を確認してください。");
                }
                finally
                {
                    try { agent.CloseServer(); } catch {}
                    try { if (created) Directory.Delete(folder,true); } catch {}
                }
            }
        }

        // The server's write accepts only a voice ID. Check a fresh snapshot
        // immediately before writing, then read it back. Never auto-retry a write.
        internal static CodexVoices ApplySettings(Func<string,object,Map> rpc, bool change, string expected, string target)
        {
            const string read = "account/voiceSettings/read";
            var language = new { spokenLanguage = "ja" };
            var before = ParseSettings(rpc(read,language));
            if (!change) return before;
            if (expected == null || before.Selected != expected)
                throw new SettingsFailure("現在の声が変わりました。一覧を開き直して選んでください。");
            if (!ValidId(target) || !Array.Exists(before.Options, v => v.Id == target))
                throw new SettingsFailure("選んだ声が現在の一覧にありません。別の声を選んでください。");
            if (target == before.Selected) return before;
            rpc("account/voiceSettings/write", new { voice = target });
            CodexVoices after;
            try { after = ParseSettings(rpc(read,language)); }
            catch { throw new SettingsFailure(NotVerified); }
            if (after.Selected != target) throw new SettingsFailure(NotVerified);
            return after;
        }

        static bool ValidId(string id)
        {
            return !String.IsNullOrEmpty(id) && id.Length <= 128 &&
                Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9_.-]*\z");
        }

        static string DisplayText(string text, int limit)
        {
            if (String.IsNullOrEmpty(text)) return "";
            text = Regex.Replace(text, @"[\s\p{Cc}\p{Cf}]+", " ").Trim();
            if (text.Length <= limit) return text;
            return text.Substring(0, Char.IsHighSurrogate(text[limit-1]) ? limit-1 : limit);
        }

        internal static Uri VoicePreview(string raw)
        {
            Uri uri;
            if (String.IsNullOrEmpty(raw) || raw.Length > 4096 || Regex.IsMatch(raw,@"[\s\\\p{Cc}\p{Cf}]") ||
                !Uri.TryCreate(raw, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.Port != 443 || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 ||
                uri.HostNameType != UriHostNameType.Dns ||
                !Regex.IsMatch(uri.Host,@"\A(?:[A-Za-z0-9-]+\.)+oaistatic\.com\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
                !uri.AbsolutePath.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase)) return null;
            return uri;
        }

        static CodexVoices ParseSettings(Map response)
        {
            string selected = Str(response,"selected");
            var list = Get(response,"voices") as IEnumerable;
            if (selected == null || (selected != "" && !ValidId(selected)) || list == null)
                throw new SettingsFailure("現在の声を確認できませんでした。もう一度一覧を開いてください。");
            var choices = new List<VoiceChoice>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object value in list)
            {
                var row = value as Map;
                string id = Str(row,"voice");
                if (!ValidId(id) || !ids.Add(id)) continue;
                string name = DisplayText(Str(row,"name"),80);
                choices.Add(new VoiceChoice {
                    Id = id, Name = name.Length == 0 ? id : name,
                    Description = DisplayText(Str(row,"description"),300),
                    Accent = DisplayText(Str(row,"accent"),80),
                    Preview = VoicePreview(Str(row,"previewUrl"))
                });
            }
            if (choices.Count == 0) throw new SettingsFailure("選べる声が見つかりませんでした。");
            return new CodexVoices { Selected = selected, Options = choices.ToArray() };
        }
    }
}
