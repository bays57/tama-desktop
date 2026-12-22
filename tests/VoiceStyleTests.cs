using System;
using System.Collections.Generic;

namespace NagiDesk
{
    internal static class VoiceStyleTests
    {
        static void Check(bool ok){if(!ok)throw new Exception("Invalid voice style");}
        static void Main(){
            var ids=new HashSet<string>();
            var keys=new HashSet<string>();
            Check(VoiceStyle.Find(null)==VoiceStyle.Plain&&VoiceStyle.Find("unknown")==VoiceStyle.Plain);
            Check(VoiceStyle.All.Length==6);
            Check(VoiceAudition.Matches(VoiceStyle.Sample));
            Check(VoiceAudition.Matches("「お帰り。ねぇ、きょうはどんな遊びを思いついたの？」"));
            Check(!VoiceAudition.Matches("おかえり。")&&!VoiceAudition.Matches(VoiceStyle.Sample+"長く話す"));
            var cue=new byte[48*1000];
            cue[1]=120;cue[cue.Length-1]=120;
            var paced=VoiceAudition.CompactCue(cue);
            Check(paced.Length==48*600&&paced[450*48+1]==120&&paced[paced.Length-1]==120);
            foreach(var s in VoiceStyle.All){
                Check(ids.Add(s.Id)&&keys.Add(s.CacheKey)&&VoiceStyle.Find(s.Id)==s);
                Check(s.Script().Contains(VoiceStyle.Sample)&&s.Script().Contains(s.Acting));
                Check(VoiceStyle.Display(s.Base)!="現在の声");
                var prompt=Chat.DirectPrompt(s.Perform("たま"),"ゲーム制作",new List<string>{"考え中","いいね"},"メモ");
                Check(prompt.Instructions.Contains("ゲーム制作")&&Array.Exists(prompt.Items,m=>m.role=="user"&&m.text=="考え中")&&prompt.Instructions.Contains(s.Acting));
                Check(!s.Script().Contains("ゲーム制作")&&!s.Script().Contains("考え中"));
                if(s==VoiceStyle.Plain)Check(s.Perform("たま")=="たま"&&s.MakeFx()==null);
                else Check(s.Acting.Length>12&&s.MakeFx().LatencySamples==1152&&s.MakeFx().Process(new byte[960]).Length==960);
            }
            Check(VoiceStyle.Find("nebula").Pitch<0&&VoiceStyle.Find("dusk").Pitch>0);
            Console.WriteLine("Voice style routing, prompts, captions and effect settings passed.");
        }
    }
}
