using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace NagiDesk
{
    internal static class PersonalityTests
    {
        [STAThread]
        static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try{
                Chat.TestPersonality();
                Chat.TestPersonalityDialog();
                Console.WriteLine("PASS: personality defaults, live changes, memory roles, save failure, restart, reset and damaged data.");
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{app.Shutdown();}
        }
    }

    internal sealed partial class Chat
    {
        internal static void TestPersonalityDialog(){
            string id="test-panel-"+Guid.NewGuid().ToString("N");
            var host=new Chat(delegate{},null,id);
            try{
                host.provider.SelectedIndex=0;
                Func<MenuItem> open=()=>(MenuItem)host.Options().Items[0];
                CheckPersonality((string)open().Header=="人格設定…"&&open().IsEnabled,"open from the settings menu");
                host.pending=new System.Threading.CancellationTokenSource();
                host.Controls();
                CheckPersonality(!open().IsEnabled,"busy");
                host.pending.Dispose();host.pending=null;host.Controls();
                string original=host.persona;
                host.entry.Text="そのまま残す";
                for(int i=0;i<2;i++){
                    int pass=i;
                    Exception failure=null;
                    host.Dispatcher.BeginInvoke(new Action(delegate{
                        var dialog=host.personalityDialog;
                        try{
                            CheckPersonality(dialog!=null&&dialog.IsVisible,"modal dialog");
                            dialog.Exercise(pass);
                        }catch(Exception e){failure=e;if(dialog!=null)dialog.Close();}
                    }));
                    open().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    if(failure!=null)throw failure;
                    CheckPersonality(host.personalityDialog==null&&host.entry.Text=="そのまま残す","closed and kept draft");
                    if(i==0)CheckPersonality(host.persona==original&&Notebook.LoadPrivate(host.personalityKey)=="","cancel without writing");
                    else CheckPersonality(host.persona.Contains("花を見る相棒")&&host.persona.Contains("・質問で終わらない")&&host.profile.Cute==3&&
                        host.profile.Memories=="秋の散歩"&&!host.persona.Contains("秋の散歩"),"save from UI");
                }
            }finally{host.Finish();Notebook.SavePrivate(host.personalityKey,"");}
        }
        sealed partial class PersonalityDialog
        {
            internal void Exercise(int pass){
                string[] before={replies[0].Text,replies[1].Text,replies[2].Text};
                for(int i=0;i<sliders.Length;i++){
                    sliders[i].Value=1;
                    CheckPersonality(before[i]!=replies[i].Text,"local preview");
                }
                for(int i=0;i<tabs.Length;i++){
                    tabs[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));UpdateLayout();
                    CheckPersonality(body.Content==pages[i]&&pages[i].ActualWidth>0,"switch page");
                }
                memories.Text="秋の散歩";likes.Text="梨";orders.Text="返事は一文";
                reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckPersonality(sliders[0].Value==4&&sliders[1].Value==5&&sliders[2].Value==5&&
                    likes.Text==new Personality().Likes&&orders.Text==""&&memories.Text=="秋の散歩","reset preserves memories");
                bond.Text="花を見る相棒";orders.Text="質問で終わらない";sliders[0].Value=3;
                Height=420;SelectPage(1);UpdateLayout();
                CheckPersonality(body.ScrollableHeight>0&&save.IsVisible,"compact window scrolls");
                if(pass==0){Close();return;}
                extra.Text="sk-"+new string('X',22);
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckPersonality(IsVisible&&notice.Text.Contains("API")&&host.profile.Cute==4,"unsafe input rejected");
                extra.Clear();
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                CheckPersonality(!IsVisible,"save closes dialog");
            }
        }

        static void CheckPersonality(bool ok,string label){
            if(!ok)throw new InvalidOperationException(label);
        }

        internal static void TestPersonality(){
            string id="test-personality-"+Guid.NewGuid().ToString("N"),store=null;
            Action<Action<Chat>> session=visit=>{
                var host=new Chat(delegate{},null,id);
                try{
                    CheckPersonality(host.personalityKey.Contains(id)&&host.personalityKey!=id,"isolated personality key");
                    store=host.personalityKey;
                    host.provider.SelectedIndex=3;
                    visit(host);
                }finally{host.Finish();}
            };
            var custom=new Personality{
                Cute=2,Empathy=3,Candor=4,Bond="天文部の相棒",Likes="青い金平糖",Feelings="うれしいと早口",
                Speech="語尾はだね",Examples="僕の勝ちだね",Extra="雨の日は鼻歌",Orders="返事は二文まで",Memories="一緒に夏の大三角を見た"
            };
            string initial=null,dragon=null;
            try{
                session(host=>{
                    initial=host.persona;
                    CheckPersonality(!host.personalityUnreadable&&host.profile.Cute==4&&host.profile.Empathy==5&&
                        host.profile.Candor==5&&initial.Contains("星雲の子"),"fresh profile");
                    host.entry.Text="下書き";host.History.Add("質問");host.History.Add("返事");
                    string error;
                    foreach(var tweak in new[]{new Personality{Cute=1},new Personality{Empathy=1},new Personality{Candor=1}}){
                        CheckPersonality(host.TrySavePersonality(tweak,out error)&&host.persona!=initial,"slider affects instructions");
                    }
                    CheckPersonality(host.TrySavePersonality(custom,out error),"save custom profile");
                    foreach(var field in new[]{custom.Bond,custom.Likes,custom.Feelings,custom.Speech,custom.Examples,custom.Extra,custom.Orders})
                        CheckPersonality(host.persona.Contains(field),"edited text reaches the next prompt");
                    CheckPersonality(host.entry.Text=="下書き"&&host.History.Count==2&&host.History[1]=="返事","preserve draft and thread");
                    CheckPersonality(host.ApplyLook(true),"switch appearance");
                    dragon=host.persona;
                    CheckPersonality(dragon.Contains("青晶の竜")&&!dragon.Contains("星雲の子")&&dragon.Contains(custom.Bond),"shared across looks");
                    host.TestPersonalityMemo(custom);

                    string saved=Notebook.LoadPrivate(store);
                    string fakeKey="sk-"+new string('X',24);
                    foreach(var bad in new[]{new Personality{Cute=0},new Personality{Empathy=6},new Personality{Candor=-1},
                        new Personality{Likes=new string('あ',5000)},new Personality{Extra=fakeKey},new Personality{Memories=fakeKey},
                        new Personality{Orders=new string('あ',Personality.OrdersLimit+1)},new Personality{Orders=fakeKey},
                        new Personality{Examples="ghp_"+new string('X',24)}}){
                        CheckPersonality(!host.TrySavePersonality(bad,out error)&&!String.IsNullOrWhiteSpace(error)&&
                            !error.Contains(fakeKey),"reject invalid settings without echoing secrets");
                    }
                    // Deny File.Replace on the test item to exercise a real persistence failure.
                    string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "NagiDesk","private-"+store+".bin");
                    using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)){
                        CheckPersonality(!host.TrySavePersonality(new Personality{Extra="未保存"},out error)&&
                            !String.IsNullOrWhiteSpace(error),"failed write reported");
                    }
                    CheckPersonality(host.persona==dragon&&host.profile.Bond==custom.Bond&&Notebook.LoadPrivate(store)==saved,
                        "unsaved profile does not replace working settings");
                });
                session(host=>{
                    CheckPersonality(host.DragonLook&&host.persona==dragon&&host.profile.Cute==custom.Cute&&
                        host.profile.Empathy==custom.Empathy&&host.profile.Candor==custom.Candor,"restore edited profile");
                    host.SetMode(1);
                    host.TestPersonalityMemo(custom);
                    string error;
                    CheckPersonality(host.ApplyLook(false)&&host.TrySavePersonality(new Personality(),out error)&&
                        host.persona==initial&&!host.ConversationMemo("個別メモ").Contains(custom.Memories),"reset in place");
                });
                session(host=>CheckPersonality(!host.personalityUnreadable&&host.persona==initial&&
                    String.IsNullOrEmpty(host.profile.Memories),"reset survives restart"));
                // Profiles saved before speaking orders existed have no such field.
                Notebook.SavePrivate(store,"{\"Cute\":3,\"Empathy\":5,\"Candor\":5,\"Extra\":\"雨の日は鼻歌\"}");
                session(host=>CheckPersonality(!host.personalityUnreadable&&host.profile.Cute==3&&host.profile.Orders==""&&
                    host.persona.Contains("雨の日は鼻歌")&&!host.persona.Contains("話し方の注文"),"older profile"));
                const string broken="{broken";
                Notebook.SavePrivate(store,broken);
                session(host=>CheckPersonality(host.personalityUnreadable&&host.persona==initial&&
                    Notebook.LoadPrivate(store)==broken,"safe fallback preserves unreadable data"));
            }finally{
                if(store!=null)Notebook.SavePrivate(store,"");
                Notebook.SavePrivate(id,"");
            }
        }

        void TestPersonalityMemo(Personality expected){
            string memory=expected.Memories,memo=ConversationMemo("個別メモ");
            CheckPersonality(!persona.Contains(memory)&&memo.Contains(memory)&&memo.Contains("個別メモ")&&
                ConversationMemo("").Contains(memory),"shared memory stays separate from instructions");
            string text=CodexChat.Compose(persona,Mode,History.ToArray(),"こんにちは",null,null,memo);
            CheckPersonality(text.Contains(expected.Speech)&&text.Contains(memory),"text prompt");
            var call=DirectPrompt(persona,Mode,History,memo);
            CheckPersonality(call.Instructions.Contains(expected.Speech)&&!call.Instructions.Contains(memory)&&
                Array.Exists(call.Items,item=>item.role=="user"&&item.text.Contains(memory))&&
                !Array.Exists(call.Items,item=>item.role=="developer"&&item.text.Contains(memory)),"direct call roles");
            var json=new JavaScriptSerializer();
            var live=json.Deserialize<Dictionary<string,object>>(Realtime.Session(persona,Mode,History.ToArray(),memo,false));
            var session=(Dictionary<string,object>)live["session"];
            CheckPersonality(((string)session["instructions"]).Contains(expected.Speech)&&
                !((string)session["instructions"]).Contains(memory)&&json.Serialize(session["input"]).Contains(memory),"live call roles");
        }
    }
}
