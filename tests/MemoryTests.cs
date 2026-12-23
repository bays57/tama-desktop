// Compile alongside src/*.cs and the usual resources with /main:NagiDesk.MemoryTests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    internal static class MemoryTests
    {
        internal const string Nothing="{\"add\":[],\"remove\":[]}";

        [STAThread]
        static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string id="test-memory-"+Guid.NewGuid().ToString("N");
            app.Dispatcher.BeginInvoke(new Action(async delegate{
                int code=1;
                try{
                    Conversations(id+"-log");
                    Judgements();
                    await Chat.TestTalks(id);
                    await Chat.TestOrders(id);
                    Console.WriteLine("PASS: saved conversations, restart, reset, unreadable data, failed writes and lasting speaking orders.");
                    code=0;
                }catch(Exception e){Console.Error.WriteLine(e);}
                finally{
                    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NagiDesk");
                    foreach(string file in Directory.GetFiles(root,"private-"+id+"*"))File.Delete(file);
                    app.Shutdown(code);
                }
            }));
            return app.Run();
        }

        internal static void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException("Memory test failed: "+name);
        }
        internal static string FileOf(string item)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NagiDesk","private-"+item+".bin");
        }
        static List<string> Lines(params string[] lines){return new List<string>(lines);}

        static void Conversations(string scope)
        {
            int failures=0;
            var log=new TalkLog(scope,reason=>Interlocked.Increment(ref failures));
            Check(log.Load(1,0).Length==0&&log.Flush(0),"nothing stored");
            string odd="「宝箱」\n<b>&'\"\\ 😀";
            log.Save(1,0,Lines("おはよう",odd));
            log.Save(1,1,Lines("別の話題","返事"));
            Check(log.Flush(5000),"written");
            Check(String.Join("|",log.Load(1,0))=="おはよう|"+odd&&log.Load(1,1)[0]=="別の話題"&&log.Load(2,0).Length==0,
                "exact text, one file per conversation");
            Check(Notebook.LoadPrivate(log.Id(1,0)).Contains("おはよう")&&
                !File.ReadAllText(FileOf(log.Id(1,0))).Contains("おはよう"),"encrypted on disk");

            var growing=new List<string>();
            for(int i=0;i<200;i++){
                growing.Add("発言"+i);growing.Add("返事"+i);
                if(growing.Count>TalkLog.Lines)growing.RemoveRange(0,2);
                log.Save(1,0,growing);
            }
            Check(log.Flush(5000),"burst written");
            var last=log.Load(1,0);
            Check(last.Length==TalkLog.Lines&&last[0]=="発言160"&&last[last.Length-1]=="返事199","newest state wins");

            log.Save(1,0,Lines("sk-"+new string('X',24),"返事"));
            Check(log.Flush(5000)&&!Notebook.LoadPrivate(log.Id(1,0)).Contains("XXXX")&&log.Load(1,0)[1]=="返事","no credentials on disk");

            var large=new List<string>();
            for(int i=0;i<TalkLog.Lines;i++)large.Add(i+new string('あ',6000));
            log.Save(1,0,large);
            Check(log.Flush(9000),"large conversation written");
            last=log.Load(1,0);
            Check(last.Length>40&&last.Length<TalkLog.Lines&&last.Length%2==0&&last[last.Length-1]==large[large.Count-1]&&
                Int32.Parse(last[0].TrimEnd('あ'))%2==0,"oldest exchanges make room");

            Check(failures==0,"no failure so far");
            using(File.Open(FileOf(log.Id(1,0)),FileMode.Open,FileAccess.Read,FileShare.None)){
                log.Save(1,0,Lines("書けない","はず"));
                Check(log.Flush(5000)&&failures==1,"failed write reported");
            }
            Check(log.Load(1,0).Length==last.Length,"failed write keeps the previous file");
            log.Save(1,0,Lines());
            Check(log.Flush(5000)&&!File.Exists(FileOf(log.Id(1,0)))&&log.Load(1,0).Length==0&&log.Load(1,1).Length==2,"delete one");

            var many=new string[TalkLog.Lines+4];
            for(int i=0;i<many.Length;i++)many[i]="行"+i;
            Notebook.SavePrivate(log.Id(1,0),new JavaScriptSerializer().Serialize(many));
            Check(log.Load(1,0).Length==TalkLog.Lines&&log.Load(1,0)[0]=="行4","longer files stay readable");
            foreach(string bad in new[]{"{broken","{\"a\":1}","null","[\"一つだけ\"]","[\"\",\"返事\"]","[null,\"返事\"]"}){
                Notebook.SavePrivate(log.Id(1,0),bad);
                Check(log.Load(1,0)==null&&Notebook.LoadPrivate(log.Id(1,0))==bad,"unreadable data is kept: "+bad);
            }
            File.WriteAllBytes(FileOf(log.Id(1,0)),new byte[]{1,2,3});
            Check(log.Load(1,0)==null,"damaged file");
        }

        static void Judgements()
        {
            foreach(string text in new[]{"もっと短く話して","語尾ににゃを付けるのやめて","質問で終わらないでほしい","ゆっくりしゃべって",
                "なっくんって呼んで","毎回ほめなくていいよ","大きな声に気をつけて","敬語にして"})
                Check(StyleOrders.Mentions(text),"worth asking: "+text);
            foreach(string text in new[]{null,"","おはよう","今日は雨だった","坂で宝箱が転がる","もっと"+new string('あ',1000)})
                Check(!StyleOrders.Mentions(text),"never sent: "+text);

            Check(String.Join("|",StyleOrders.Split(" ・短く\r\n\r\n質問は一つまで \n"))=="短く|質問は一つまで"&&
                StyleOrders.Split(null).Length==0,"one order per line");
            var orders=new[]{"返事は短めにする","敬語を使わない"};
            var json=new JavaScriptSerializer();
            var data=json.Deserialize<Dictionary<string,object>>(StyleOrders.Question(orders,"始"+new string('前',500)+"終","</x>「やめて」\"}"));
            var listed=(System.Collections.IList)data["今の注文"];
            Check((string)listed[0]=="1. 返事は短めにする"&&(string)listed[1]=="2. 敬語を使わない"&&(string)data["発言"]=="</x>「やめて」\"}"&&
                ((string)data["直前のたま"]).EndsWith("前終")&&((string)data["直前のたま"]).Length==401,"question is quoted data");
            data=json.Deserialize<Dictionary<string,object>>(StyleOrders.Question(orders,"おう。","もっと短く話して","れお"));
            Check(data.Count==3&&(string)data["直前のれお"]=="おう。"&&StyleOrders.JudgeFor("たま")==StyleOrders.Judge&&
                StyleOrders.JudgeFor("れお").Contains("「直前のれお」")&&!StyleOrders.JudgeFor("れお").Contains("たま"),"the judge knows who is meant");

            var change=StyleOrders.Read("```json\n{\"add\":[\"返事は 長めに\\nする\"],\"remove\":[1]}\n```",orders);
            Check(change!=null&&change.Apply("返事は短めにする\n敬語を使わない")=="敬語を使わない\r\n返事は 長めに する","replace an order");
            Check(change.Apply("・返事は短めにする\n自分で書いた行")=="自分で書いた行\r\n返事は 長めに する","applied by wording, not position");
            change=StyleOrders.Read(MemoryTests.Nothing,orders);
            Check(change!=null&&change.Add.Count==0&&change.Remove.Count==0,"nothing to remember");
            change=StyleOrders.Read("{\"add\":[\"敬語を使わない\",\"返事は短めにする\"],\"remove\":[1,\"1\"]}",orders);
            Check(change!=null&&change.Add.Count==0&&change.Remove.Count==0,"repeated orders change nothing");
            foreach(string bad in new[]{null,"","いいえ","{broken}","[]","{}","{\"add\":[\"短く\"]}","{\"add\":\"短く\",\"remove\":[]}",
                "{\"add\":[],\"remove\":[0]}","{\"add\":[],\"remove\":[3]}","{\"add\":[],\"remove\":[1.5]}","{\"add\":[1],\"remove\":[]}",
                "{\"add\":[\" \"],\"remove\":[]}","{\"add\":[\""+new string('あ',StyleOrders.Length+1)+"\"],\"remove\":[]}",
                "{\"add\":[\"sk-"+new string('X',24)+"\"],\"remove\":[]}","{\"add\":[\"一\",\"二\",\"三\",\"四\"],\"remove\":[]}"})
                Check(StyleOrders.Read(bad,orders)==null,"unclear answer ignored: "+bad);
        }
    }

    internal sealed partial class Chat
    {
        static async Task WaitMemory(Func<bool> done,string name)
        {
            var clock=Stopwatch.StartNew();
            while(!done()){
                if(clock.ElapsedMilliseconds>5000)throw new TimeoutException(name);
                await Task.Delay(15);
            }
        }
        bool Shows(string text)
        {
            foreach(var item in lines.Children){
                var label=item as TextBlock;
                if(label!=null&&label.Text.Contains(text))return true;
            }
            return false;
        }
        void Exchange(string mine,string reply){AppendLine(true,mine);AppendLine(false,reply);}

        internal static async Task TestTalks(string id)
        {
            string scope=id+"-talk";
            Func<bool,Chat> open=remember=>{
                var chat=new Chat(delegate{},null,id);
                chat.ProviderId=0;
                if(remember)chat.Remember(scope,(c,k,q,t)=>{throw new InvalidOperationException("Unexpected judge");});
                return chat;
            };
            Func<int,int,string> stored=(provider,mode)=>Notebook.LoadPrivate(scope+"-"+provider+"-"+mode);

            var host=open(false);
            try{
                host.ProviderId=1;host.Exchange("練習","返事");
                MemoryTests.Check(host.talks==null&&stored(1,0)=="","previews and tests keep nothing");
            }finally{host.Finish();}

            host=open(true);
            try{
                host.entry.Text="うなずいて";host.Submit();
                await WaitMemory(()=>host.pending==null&&host.History.Count==2,"demo reply");
                host.ProviderId=1;
                MemoryTests.Check(host.History.Count==0&&!host.status.Text.Contains("前回"),"fresh conversation");
                host.AppendLine(true,"今日は雨");
                MemoryTests.Check(host.talks.Flush(5000)&&stored(1,0)=="","half an exchange is not saved");
                host.AppendLine(false,"傘、持った？");host.AppendLine(false,"寒いね");
                host.SetMode(1);host.Exchange("宝箱が転がる","追いかけたい");
                // The app is closed in the middle of a call.
                host.ProviderId=4;
                ++host.session;host.inCall=host.handsFree=host.listening=true;
                host.Exchange("聞こえる？","聞こえるよ");host.AppendLine(true,"またね");
            }finally{host.Finish();}
            MemoryTests.Check(stored(0,0)==""&&stored(4,1).Contains("またね")&&stored(4,1).Contains("通話終了"),"saved on exit, demo excluded");

            host=open(true);
            try{
                host.ProviderId=1;
                MemoryTests.Check(String.Join("|",host.History)=="今日は雨|傘、持った？\n寒いね"&&host.status.Text.Contains("前回")&&
                    host.lines.Children.Count==2,"restored and shown");
                host.SetMode(1);
                MemoryTests.Check(host.History[0]=="宝箱が転がる","topics stay apart");
                host.SetMode(0);
                MemoryTests.Check(host.History.Count==2&&!host.status.Text.Contains("前回"),"restored once");
                host.ProviderId=2;
                MemoryTests.Check(host.History.Count==0,"connections stay apart");
                host.Exchange("5.5 です","うん");
                host.ProviderId=6;
                MemoryTests.Check(host.History.Count==0&&Notebook.Read(6,0)!=null,"both Claude models too");
                host.SetMode(1);host.Exchange("5.6 です","うん");
                MemoryTests.Check(host.talks.Flush(5000)&&stored(2,0).Contains("5.5")&&stored(6,1).Contains("5.6")&&stored(6,0)=="","one file each");
                host.SetMode(0);host.ProviderId=1;
                using(File.Open(MemoryTests.FileOf(scope+"-1-0"),FileMode.Open,FileAccess.Read,FileShare.None)){
                    host.Exchange("書けない","どうしたの");
                    await WaitMemory(()=>host.Shows("自動保存できませんでした"),"failure shown");
                }
                host.Exchange("もう一度","どうぞ");
                MemoryTests.Check(host.talks.Flush(5000)&&stored(1,0).Contains("書けない")&&stored(1,0).Contains("もう一度"),"next save recovers");
                host.ResetTalk();
                MemoryTests.Check(host.History.Count==0&&host.talks.Flush(5000)&&stored(1,0)==""&&stored(1,1)!="","reset deletes one conversation");
            }finally{host.Finish();}

            Notebook.SavePrivate(scope+"-1-0","{broken");
            host=open(true);
            try{
                host.ProviderId=1;
                MemoryTests.Check(host.History.Count==0&&host.Shows("読み込めません"),"unreadable conversation explained");
                host.Exchange("新しい話","うん");
                MemoryTests.Check(host.talks.Flush(5000)&&stored(1,0)=="{broken"&&host.Shows("読み込めません"),"unreadable data is not replaced");
                host.ResetTalk();host.Exchange("やり直し","うん");
                MemoryTests.Check(host.talks.Flush(5000)&&stored(1,0).Contains("やり直し")&&!host.Shows("読み込めません"),"saving resumes after reset");
            }finally{host.Finish();}
        }

        internal static async Task TestOrders(string id)
        {
            string scope=id+"-orders",store=null;
            var asked=new List<string>();
            TaskCompletionSource<string> answer=null;
            var stop=CancellationToken.None;
            Func<Chat> open=delegate{
                var chat=new Chat(delegate{},null,id);
                chat.Remember(scope,(connection,secret,question,token)=>{
                    MemoryTests.Check(connection==1&&secret=="fixture-credential","same connection and key");
                    asked.Add(question);answer=new TaskCompletionSource<string>();stop=token;
                    return answer.Task;
                });
                chat.ProviderId=1;chat.key.Password="fixture-credential";
                store=chat.personalityKey;
                return chat;
            };
            var host=open();
            Func<string,string,Task> judge=async (message,verdict)=>{
                int before=asked.Count;
                host.Exchange(message,"うん");
                MemoryTests.Check(asked.Count==before+1&&host.judging!=null,"judged in the background: "+message);
                answer.SetResult(verdict);
                await WaitMemory(()=>host.judging==null,"judgement finished");
            };
            try{
                string plain=host.persona;
                host.Exchange("おはよう","おはよう。何が見えるかな？");
                MemoryTests.Check(asked.Count==0,"ordinary talk is not judged");
                host.AppendLine(true,"もっと短く話して");
                MemoryTests.Check(asked.Count==0,"waits for the reply");
                host.AppendLine(false,"わかった");host.AppendLine(false,"短くね");
                MemoryTests.Check(asked.Count==1&&asked[0].Contains("もっと短く話して")&&asked[0].Contains("何が見えるかな"),"asked once, with context");
                MemoryTests.Check(!host.CanEditPersonality,"no editing while judging");
                answer.SetResult("{\"add\":[\"返事は短めにする\"],\"remove\":[]}");
                await WaitMemory(()=>host.judging==null,"first order");
                MemoryTests.Check(host.profile.Orders=="返事は短めにする"&&host.persona.StartsWith(plain)&&host.persona.EndsWith("・返事は短めにする")&&
                    host.Shows("覚えました")&&host.CanEditPersonality,"remembered in the persona");

                await judge("敵をもっと増やしてほしい",MemoryTests.Nothing);
                MemoryTests.Check(host.profile.Orders=="返事は短めにする"&&!host.Shows("覚えました"),"not an order");
                await judge("やっぱり長めに話して","{\"add\":[\"返事は長めにする\"],\"remove\":[1]}");
                MemoryTests.Check(host.profile.Orders=="返事は長めにする"&&!host.persona.Contains("返事は短めにする"),"newer order replaces the older");
                await judge("敬語はやめて","わかりません");
                MemoryTests.Check(host.profile.Orders=="返事は長めにする"&&host.Shows("確かめられませんでした"),"unclear answer changes nothing");

                host.Exchange("敬語はやめて","うん");
                answer.SetException(new InvalidOperationException("offline"));
                await WaitMemory(()=>host.judging==null,"failed judge");
                MemoryTests.Check(host.profile.Orders=="返事は長めにする"&&host.CanEditPersonality,"failure is harmless");

                // The second message is judged only after the first, and sees its result.
                int count=asked.Count;
                host.Exchange("敬語はやめて","うん");host.Exchange("質問で終わらないで","うん");
                MemoryTests.Check(asked.Count==count+1,"one at a time");
                answer.SetResult("{\"add\":[\"敬語を使わない\"],\"remove\":[]}");
                await WaitMemory(()=>asked.Count==count+2,"next in line");
                MemoryTests.Check(asked[count+1].Contains("2. 敬語を使わない"),"sees the newest orders");
                answer.SetResult("{\"add\":[\"質問で終わらない\"],\"remove\":[]}");
                await WaitMemory(()=>host.judging==null,"queue finished");
                MemoryTests.Check(host.profile.Orders=="返事は長めにする\r\n敬語を使わない\r\n質問で終わらない","orders in sequence");
                await judge("さっきの敬語の話はやめて","{\"add\":[],\"remove\":[2]}");
                MemoryTests.Check(host.profile.Orders=="返事は長めにする\r\n質問で終わらない"&&host.Shows("取り消しました"),"withdrawn");

                string error;
                MemoryTests.Check(host.TrySavePersonality(host.profile.WithOrders(new string('あ',Personality.OrdersLimit-3)),out error),"nearly full");
                await judge("ゆっくり話して","{\"add\":[\"ゆっくり話す\"],\"remove\":[]}");
                MemoryTests.Check(!host.profile.Orders.Contains("ゆっくり")&&host.Shows("いっぱい"),"a full list is reported");
                MemoryTests.Check(host.TrySavePersonality(host.profile.WithOrders("質問で終わらない"),out error),"room again");
                using(File.Open(MemoryTests.FileOf(store),FileMode.Open,FileAccess.Read,FileShare.None))
                    await judge("ゆっくり話して","{\"add\":[\"ゆっくり話す\"],\"remove\":[]}");
                MemoryTests.Check(host.profile.Orders=="質問で終わらない"&&host.Shows("保存できませんでした"),"failed save is reported");

                host.ProviderId=0;count=asked.Count;
                host.Exchange("もっと短く話して","うん");
                MemoryTests.Check(asked.Count==count,"the demo asks nobody");
                host.ProviderId=1;host.key.Password="fixture-credential";
                MemoryTests.Check(host.ApplyLook(Look.Dragon)&&host.persona.Contains("青晶の竜")&&host.persona.Contains("・質問で終わらない"),"both looks");
                // れお has orders of its own.
                MemoryTests.Check(host.ApplyLook(Look.Reo)&&host.profile.Orders==""&&!host.persona.Contains("・質問で終わらない"),"not told to Reo");
                await judge("敬語にして","{\"add\":[\"敬語で話す\"],\"remove\":[]}");
                MemoryTests.Check(asked[asked.Count-1].Contains("直前のれお")&&host.profile.Orders=="敬語で話す"&&host.persona.EndsWith("・敬語で話す"),"told to Reo");
                host.Exchange("もっと短く話して","おう");
                MemoryTests.Check(!host.ApplyLook(Look.Cloud)&&host.Body==Look.Reo,"no change of speaker while judging");
                answer.SetResult(MemoryTests.Nothing);
                await WaitMemory(()=>host.judging==null,"judgement for Reo");
                MemoryTests.Check(host.ApplyLook(Look.Cloud)&&host.profile.Orders=="質問で終わらない","not told to Tama");
                host.Exchange("もっと短く話して","うん");
            }finally{host.Finish();}
            MemoryTests.Check(stop.IsCancellationRequested,"closing stops the judge");
            answer.TrySetResult("{\"add\":[\"遅すぎた注文\"],\"remove\":[]}");
            await Task.Delay(50);

            host=open();
            try{
                MemoryTests.Check(host.profile.Orders=="質問で終わらない"&&host.persona.Contains("・質問で終わらない"),"orders survive a restart");
            }finally{host.Finish();}

            Notebook.SavePrivate(store,"{broken");
            int calls=asked.Count;
            host=open();
            try{
                host.Exchange("もっと短く話して","うん");
                MemoryTests.Check(asked.Count==calls&&Notebook.LoadPrivate(store)=="{broken","unreadable personality is not replaced");
            }finally{host.Finish();}
        }
    }
}
