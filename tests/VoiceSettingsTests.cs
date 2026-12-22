using System;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace NagiDesk
{
    // No CLI, account, preview URL request, WebRTC or audio devices in this suite.
    static class VoiceSettingsTests
    {
        static void Check(bool condition, string details)
        {
            if (!condition) throw new Exception("VoiceSettings: " + details);
        }

        sealed class Fake
        {
            public int Reads, Writes;
            public string Current = "old";
            public bool IgnoreWrite;
            public Map Rpc(string method, object args)
            {
                var payload = new JavaScriptSerializer().Serialize(args);
                if (method == "account/voiceSettings/write")
                {
                    Check(Reads == 1 && Writes == 0 && payload == "{\"voice\":\"new-1\"}", "unexpected write");
                    Writes++;
                    if (!IgnoreWrite) Current = "new-1";
                    return new Map();
                }
                Check(method == "account/voiceSettings/read" && payload == "{\"spokenLanguage\":\"ja\"}", "read method or language");
                Reads++;
                return new Map {
                    {"selected",Current},
                    {"voices",new object[] {
                        new Map{{"voice","old"},{"name"," 前の\n声 "},{"accent","  日本語  "},
                            {"previewUrl","https://persistent.oaistatic.com/audio/old.m4a"}},
                        new Map{{"voice","new-1"},{"description","新しい\u202e声"},{"previewUrl","http://cdn.oaistatic.com/a.m4a"}},
                        new Map{{"voice","new-1"}},new Map{{"voice","invalid\n"}},new Map(),null
                    }}
                };
            }
        }

        static void Reject(Fake fake,string expected,string target,int writes)
        {
            try { CodexRtcAgent.ApplySettings(fake.Rpc,true,expected,target); }
            catch (InvalidOperationException)
            {
                Check(fake.Writes == writes && fake.Reads == (1+writes), "wrong operation count");
                return;
            }
            throw new Exception("VoiceSettings: expected refusal");
        }

        public static void Main()
        {
            var fake = new Fake();
            var list = CodexRtcAgent.ApplySettings(fake.Rpc,false,null,null);
            Check(fake.Reads == 1 && fake.Writes == 0 && list.Selected == "old", "read only");
            Check(list.Options.Length == 2 && list.Options[0].Name == "前の 声" &&
                list.Options[0].Accent == "日本語" && list.Options[0].Preview != null, "valid item");
            Check(list.Options[1].Name == "new-1" && list.Options[1].Description == "新しい 声" &&
                list.Options[1].Preview == null, "unsafe preview or display text");
            Reject(new Fake(),"stale","new-1",0);
            Reject(new Fake(),null,"new-1",0);
            Reject(new Fake(),"old","UNKNOWN",0);
            Reject(new Fake(),"old",null,0);
            Reject(new Fake(),"old","new-1\n",0);
            Reject(new Fake { IgnoreWrite = true },"old","new-1",1);
            fake = new Fake();
            CodexRtcAgent.ApplySettings(fake.Rpc,true,"old","old");
            Check(fake.Reads == 1 && fake.Writes == 0,"same choice");
            fake = new Fake();
            var change = CodexRtcAgent.ApplySettings(fake.Rpc,true,"old","new-1");
            Check(fake.Reads == 2 && fake.Writes == 1 && change.Selected == "new-1","verified change");
            Check(CodexRtcAgent.VoicePreview("https://cdn.oaistatic.com:443/a.M4A?version=2") != null,"CDN");
            foreach (var url in new[] { null, "file:///tmp/a.m4a","https://fakeoaistatic.com/a.m4a",
                "https://persistent.oaistatic.com.bad.test/sample.m4a","https://test@cdn.oaistatic.com/a.m4a",
                "https://cdn.oaistatic.com:444/a.m4a","https://cdn.oaistatic.com/voice.mp3",
                "https://cdn.oaistatic.com/voice#file.m4a","https://cdn.oaistatic.com/voice?file=.m4a" })
                Check(CodexRtcAgent.VoicePreview(url) == null, "rejected preview URL");
            Console.WriteLine("VoiceSettings: offline checks passed");
        }
    }
}
