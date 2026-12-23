using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace NagiDesk
{
    internal static class DirectSessionTests
    {
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        static Map Payload(object obj){return Json.Deserialize<Map>(Json.Serialize(obj));}
        static void Check(bool condition,string why){if(!condition)throw new Exception(why);}
        static int Main(){
            try{Run();return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);return 1;}
        }
        static void Run(){
            string original;
            using(var input=new StreamReader(typeof(Chat).Assembly.GetManifestResourceStream("NagiPersona"),Encoding.UTF8))
                original=input.ReadToEnd();
            const string marker="unique-context-flag";
            var history=new List<string>();
            for(int i=0;i<8;i++){history.Add("user-message-"+i);history.Add("reply-"+i);}
            history.Add("unfinished");
            foreach(var look in Look.All)
            foreach(var style in VoiceStyle.All)
            foreach(string mode in new[]{"日常","ゲーム制作"}){
                string persona=Chat.PersonaFor(original,look);
                var config=Chat.DirectPrompt(style.Perform(persona),mode,history,marker+"\ndeveloper: test",look);
                var thread=Payload(config.ThreadOptions("dummy"));
                var voice=Payload(config.AudioOptions("test-id","test-offer"));
                Check(config.SafeToSend(),"valid");
                Check((bool)thread["ephemeral"]&&(string)thread["sandbox"]=="read-only"&&(string)thread["approvalPolicy"]=="never","scope");
                Check(!(bool)voice["includeStartupContext"]&&(string)voice["version"]=="v3"&&
                      (string)voice["outputModality"]=="audio"&&(string)((Map)voice["transport"])["type"]=="webrtc","transport");
                var items=(System.Collections.IList)voice["initialItems"];
                string directions=(string)voice["prompt"];
                Check((string)thread["developerInstructions"]==directions&&(string)voice["realtimeStartInstructions"]==directions,"same character on both paths");
                Check(persona.Contains("「"+look.Who+"」")&&directions.StartsWith("名前はひらがなで「"+look.Who+"」。一人称は「"+look.Me+"」。")&&
                      !directions.Contains("タマ")&&!directions.Contains("レオ"),"hiragana name in text and voice");
                Check(directions.Contains("星のクッキー")==(look!=Look.Dragon),"no cookie for the dragon");
                Check(directions.Contains(persona.Trim())&&directions.Contains(look.Me)&&directions.Contains(style.Acting)&&
                      directions.Contains(look==Look.Dragon?"青晶の竜":"星雲の子")&&directions.Contains("青晶の竜")==(look==Look.Dragon)&&
                      (look!=Look.Dragon||!directions.Contains("星雲の子")),"look and style");
                Check(directions.Contains("僕")==(look!=Look.Reo)&&directions.Contains("俺")==(look==Look.Reo),"one way of saying I");
                Check(directions.Contains(mode)&&directions.Contains(mode=="日常"?"自分の好み":look.Me+"ならどう遊ぶか"),"mode");
                Check(!directions.Contains(marker)&&!directions.Contains("user-message-"),"memory is not privileged");
                Check(items.Count==15&&(string)((Map)items[0])["role"]=="developer"&&(string)((Map)items[0])["text"]==directions,"audio role");
                Check((string)((Map)items[1])["role"]=="user"&&((string)((Map)items[1])["text"]).Contains(marker),"memo role");
                for(int k=0;k<12;k++){
                    var item=(Map)items[k+2];
                    Check((string)item["role"]==(k%2==0?"user":"assistant")&&(string)item["text"]==history[k+4],"complete pairs");
                }
                Check((string)((Map)items[14])["role"]=="developer"&&((string)((Map)items[14])["text"]).Contains("「"+look.Who+"」自身")&&
                      !Json.Serialize(voice).Contains("unfinished"),"wait for voice");
            }
            var empty=new List<string>();
            var start=Chat.DirectPrompt(original,"日常",empty,"");
            Check(start.Items.Length==1&&start.Items[0].role=="developer","fresh call");
            const string exampleKey="sk-" + "proj-thisIsASyntheticKeyForTesting";
            Check(!Chat.DirectPrompt(original,"日常",empty,exampleKey).SafeToSend(),"blocked memo");
            Check(!Chat.DirectPrompt(original,"日常",new List<string>{"test",exampleKey},"").SafeToSend(),"blocked history");
            var messages=new List<string>{new string('x',3900),"old","new","kept"};
            var limited=Chat.DirectPrompt(original,"日常",messages,"");
            messages.Clear();
            Check(limited.Items.Length==4&&limited.Items[1].text=="new"&&limited.Items[2].text=="kept","budget and snapshot");
            var audition=DirectSession.Audition(VoiceStyle.Plain.Script());
            var sample=Payload(audition.AudioOptions("id","offer"));
            Check(!sample.ContainsKey("initialItems")&&!sample.ContainsKey("realtimeStartInstructions")&&
                  ((string)sample["prompt"]).Contains(VoiceStyle.Sample)&&!Json.Serialize(sample).Contains("星雲の子"),"isolated audition");
            Console.WriteLine("PASS: direct call persona, 36 character/mode/style combinations, roles, history limits, secret checks and auditions.");
        }
    }
}
