using System;
using System.Collections.Generic;
using System.Windows;

namespace NagiDesk {
    internal static class SyncTests {
        internal static void Expect(bool value,string field){
            if(!value)throw new InvalidOperationException(field);
        }
        [STAThread] static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Chat window=null;
            try{
                string uri=CodexSync.DraftUri;
                Expect(uri.StartsWith("codex://new?prompt=")&&uri.Length<2000&&uri.IndexOf('&')<0,"single draft");
                Expect(Uri.UnescapeDataString(uri.Substring(uri.IndexOf('=')+1))==CodexSync.Prompt,"draft contents");
                var pose=new CodexSync.Performance();
                pose.Next(0,false,1);Expect(pose.Mouth==0&&pose.State=="idle","muted");
                for(int i=1;i<=24;i++)pose.Next(i*.04,true,CodexSync.TestLevel(i*.04));
                Expect(pose.Mouth>.05&&pose.Mouth<=1&&pose.State=="voicing","animated");
                pose.Next(1.28,false,0);Expect(pose.Mouth==0&&pose.State=="settling","release");
                pose.Next(3,false,0);Expect(pose.State=="listen","pause");
                pose.Next(8,false,0);Expect(pose.State=="idle","rest");
                pose.Next(8.5,true,double.NaN);Expect(pose.Mouth==0,"skip invalid");
                var examples=new List<string>();
                for(int j=0;j<9;j++){examples.Add("q"+j);examples.Add("a"+j);}
                var config=Chat.DirectPrompt("たま","日常",examples,"test memo");
                string prompt=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(config.Items);
                Expect(prompt.Contains("q3")&&!prompt.Contains("q2")&&prompt.Contains("a8")&&prompt.Contains("test memo"),"context");
                window=new Chat(name=>{});window.CheckLinks();
                Console.WriteLine("PASS: Codex avatar cues, draft, isolated providers, direct captions, API selection and local cancellation");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(window!=null)window.Finish();app.Shutdown();}
        }
    }
    internal sealed partial class Chat {
        internal void CheckLinks(){
            Action<bool,string> check=SyncTests.Expect;
            ProviderId=3;entry.Text="下書き";
            Sync.Preview();TickLink();check(Sync.Previewing&&!Sync.Enabled,"silent preview");
            StopLink();check(!Sync.Active&&Sync.Pose.Mouth==0,"preview stop");
            ProviderId=5;
            check(DirectMode&&LiveMode&&!WithKey&&key.Password.Length==0&&apiRow.Visibility==Visibility.Collapsed&&
                !CanAttach&&entry.IsReadOnly&&entry.Text.Length==0&&!CanAttach,"keyless route");
            inCall=listening=handsFree=true;
            direct=new CodexRtc(Dispatcher,(k,v)=>{throw new Exception("unexpected event");},
                (a,b)=>{throw new Exception("unexpected device");});
            Controls();check(!CanLink&&!provider.IsEnabled&&!mike.IsEnabled,"active controls");
            LiveEvent("input","今日");LiveEvent("user","今日は？");
            LiveEvent("output","うん");LiveEvent("assistant","うん、元気だよ。");
            check(History.Count==2&&entry.Text=="","history");
            SendOrStop();check(direct==null&&CanLink&&provider.IsEnabled&&!handsFree,"stop");
            ProviderId=3;check(entry.Text=="下書き"&&History.Count==0,"restore draft");
            ProviderId=1;check(WithKey&&!LiveMode&&KeyId=="api-1","OpenAI");
            key.Password="fixed-local-test";
            ProviderId=4;check(WithKey&&LiveMode&&!DirectMode&&key.Password=="fixed-local-test"&&KeyId=="api-1","live API");
            ProviderId=5;check(key.Password==""&&History.Count==2,"API key not retained");
            SetMode(1);check(History.Count==0,"game history");
            ProviderId=2;check(WithKey&&!LiveMode&&KeyId=="api-2","Anthropic");
            key.Password="fixed-local-claude";
            ProviderId=6;check(WithKey&&!LiveMode&&ProviderName=="Anthropic"&&key.Password=="fixed-local-claude"&&KeyId=="api-2","one key for both Claude models");
            ProviderId=1;check(key.Password!="fixed-local-claude"&&KeyId=="api-1","not sent to another service");
            ProviderId=0;check(!WithKey&&!LiveMode&&CanAttach,"demo");
        }
    }
}
