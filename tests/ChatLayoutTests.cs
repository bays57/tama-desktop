using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace NagiDesk
{
    // Which controls and menu items each state shows. No window, network, microphone or stored API key.
    internal static class ChatLayoutTests
    {
        internal sealed class Quiet : IVoice
        {
            internal int Automatic;
            public double Mouth {get{return -1;}}
            public void ListenAuto(Action<string> recognized,Action<string> error){Automatic++;}
            public void Listen(Action<string> recognized,Action<string> error){}
            public void Speak(string text,Action finished,Action<string> error){}
            public void Stop(){}
            public void Dispose(){}
        }
        internal static void Check(bool ok,string name){if(!ok)throw new InvalidOperationException("Layout: "+name);}
        internal static bool Shown(UIElement element){return element.Visibility==Visibility.Visible;}
        internal static MenuItem Find(ItemsControl menu,string name)
        {
            return menu.Items.OfType<MenuItem>().FirstOrDefault(item=>((string)item.Header).StartsWith(name,StringComparison.Ordinal));
        }

        [STAThread]
        static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string id="test-layout-"+Guid.NewGuid().ToString("N");
            Chat chat=null;
            try{
                var voice=new Quiet();
                chat=new Chat(delegate{},voice,id);
                chat.CheckConnections();
                chat.CheckControls();
                chat.CheckKeyRow();
                chat.CheckCallWay(voice);
                var pet=new Desktop(chat);
                pet.CheckMenus();
                pet.CheckCall();
                chat.CheckReadAloud(id);
                foreach(double scale in new[]{1,1.25,1.5,1.75,2}){
                    var sized=new Chat(delegate{},new Quiet(),id);
                    try{sized.CheckEdges(scale);}finally{sized.Finish();}
                }
                Console.WriteLine("PASS: list of connections, chat controls by state, API key row, call choices, settings and pet menus, whole controls at 100 to 200 %.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{
                if(chat!=null)chat.Finish();
                foreach(string name in new[]{"","-aloud","-call","-roam"})Notebook.SavePrivate(id+name,"");
                app.Shutdown();
            }
        }
    }

    internal sealed partial class Chat
    {
        static void Check(bool ok,string name){ChatLayoutTests.Check(ok,name);}
        static bool Shown(UIElement element){return ChatLayoutTests.Shown(element);}

        internal void CheckConnections()
        {
            // Earlier versions stored conversations, notes and keys under these numbers.
            string[] names={"オフラインデモ","GPT-6.3 Astra  ·  API","Claude Opus 5.5  ·  API","GPT-6.3 Astra  ·  Codex",
                "GPT-Live 1.2  ·  API 通話","Codex  ·  直接通話（試験版）","Claude Opus 5.6  ·  API","Opus 5.6  ·  契約枠"};
            var list=provider.Items.Cast<Connection>().ToList();
            Check(list.OrderBy(item=>item.Number).Select(item=>item.Name).SequenceEqual(names)&&names.Length*2==Slots,"every number keeps its connection");
            Check(ModelFor(1)=="gpt-6.3-astra"&&ModelFor(2)=="claude-opus-5-5"&&ModelFor(6)=="claude-opus-5-6","the model behind each name");
            initializing=true;
            foreach(var item in list){
                provider.SelectedItem=item;Check(ProviderId==item.Number,"chosen by hand");
                provider.SelectedItem=null;ProviderId=item.Number;Check(provider.SelectedItem==item,"chosen by number");
            }
            initializing=false;
            Check(list.FindIndex(item=>item.Number==6)+1==list.FindIndex(item=>item.Number==2),"the newer Claude comes first");
            Check(list.Skip(6).All(item=>item.Note.StartsWith("通話専用",StringComparison.Ordinal)),"voice-only connections come last");
            provider.ApplyTemplate();
            var view=(Border)((Popup)provider.Template.FindName("PART_Popup",provider)).Child;
            view.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();
            var scroller=((DockPanel)view.Child).Children.OfType<ScrollViewer>().Single();
            Check(scroller.ExtentHeight>=list.Count&&scroller.ScrollableHeight==0,"the whole list is in view");
        }

        internal void CheckControls()
        {
            ProviderId=0;
            foreach(int topic in new[]{0,1}){
                SetMode(topic);
                Check(Shown(hands)&&Shown(attach)&&Shown(mike)&&!Shown(typing)&&(string)send.Content=="送信","text controls");
                Check(Shown(shareGame)&&!Shown(shareRow)&&!Shown(syncRow)&&!Shown(apiRow),"sharing in every topic, no idle strips");
                Check(status.Text=="","no standing message");
            }
            SetMode(0);ToggleSharing();
            Check(watch==null&&mode==0&&status.Text.Contains("Codex"),"offline sharing keeps the topic");

            Check(AttachMenu().Items.Count==2,"files and logs");
            logPath="C:\\play.log";
            Check(AttachMenu().Items.Count==3&&ChatLayoutTests.Find(AttachMenu(),"「play.log」")!=null,"the same log again");
            logPath=null;

            ++session;inCall=handsFree=listening=true;Controls();
            Check(!Shown(hands)&&!Shown(attach)&&!Shown(mike)&&!Shown(typing)&&send.IsEnabled&&(string)send.Content=="通話終了","one way to end a call");
            Check(((string)shut.ToolTip).Contains("通話は続きます"),"closing is not hanging up");
            var menu=Options();
            foreach(string name in new[]{"人格設定","声の設定","お散歩の設定","返事を読み上げる","この会話のメモ","この会話をリセット"})
                Check(!ChatLayoutTests.Find(menu,name).IsEnabled,"unavailable in a call: "+name);
            Check(inCall&&handsFree&&ChatLayoutTests.Find(menu,"姿の設定").IsEnabled,"the menu keeps the call");
            SendOrStop();
            Check(!inCall&&Shown(hands)&&(string)send.Content=="送信"&&(string)shut.ToolTip=="会話画面を閉じる","after a call");

            ProviderId=3;ProviderId=5;
            Check(!Shown(hands)&&!Shown(attach)&&!Shown(shareGame)&&Shown(typing)&&(string)send.Content=="通話開始","voice-only connection");
            LeaveLive();
            Check(ProviderId==3&&!Shown(typing)&&Shown(hands),"back to the connection for typing");
            ProviderId=0;
        }

        internal void CheckKeyRow()
        {
            // The handler would load the user's own key.
            initializing=true;ProviderId=1;initializing=false;SetMode(0);
            Check(Shown(apiRow)&&(string)keep.Content=="保存","asks for a missing key");
            Check(ChatLayoutTests.Find(Options(),"API キー")==null,"nothing to change yet");
            key.Password="local-fixture";savedKey=true;typedKey=false;ShowKey();
            Check(!Shown(apiRow)&&ChatLayoutTests.Find(Options(),"API キー").IsEnabled,"stored key stays out of the way");
            ReplaceKey();
            Check(Shown(apiRow)&&(string)keep.Content=="保存解除","opened from the menu");
            editKey=false;ShowKey();
            VoiceError("APIの利用上限に達しました。残高を確認するか、少し待ってください。");
            Check(!Shown(apiRow),"other errors leave it closed");
            VoiceError("認証できません。選択中のAIのAPIキーと利用権限を確認してください。");
            Check(Shown(apiRow)&&status.Text.StartsWith("認証"),"opened when the key was refused");
            key.Password="another-fixture";
            Check(Shown(apiRow)&&(string)keep.Content=="保存","a new key replaces the old one");
            initializing=true;ProviderId=0;initializing=false;key.Clear();savedKey=editKey=false;SetMode(0);
            Check(!Shown(apiRow),"no key offline");
        }

        internal void CheckCallWay(ChatLayoutTests.Quiet audio)
        {
            Check(CallWay()==0,"first choice");
            Notebook.SavePrivate(WayKey,"gpt-live");
            Check(CallWay()==4&&!LiveMode,"remembered choice");
            watch=new GameWatch("sample",false,0,()=>true,()=>true,()=>null,null);
            Check(CallWay()==0&&CallPolicy(0).Contains("共有中の画面"),"sharing keeps the current connection");
            watch=null;
            ProviderId=5;Check(CallWay()==5,"already on a voice-only connection");
            StartCall(0);
            Check(ProviderId==0&&handsFree&&audio.Automatic==1&&Notebook.LoadPrivate(WayKey)=="","call on the connection for typing");
            Pause();
        }

        // No microphone or voice engine.
        internal void PretendCall(){++session;inCall=handsFree=listening=true;Controls();LocalEvent("listening","");}

        internal void CheckReadAloud(string id)
        {
            var item=ChatLayoutTests.Find(Options(),"返事を読み上げる");
            Check(!aloud&&!item.IsChecked,"silent at first");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(aloud&&ChatLayoutTests.Find(Options(),"返事を読み上げる").IsChecked,"turned on from the menu");
            var next=new Chat(delegate{},new ChatLayoutTests.Quiet(),id);
            try{Check(next.aloud,"kept after a restart");}finally{next.Finish();}
            ReadAloud(false);
            Check(!aloud&&Notebook.LoadPrivate(AloudKey)=="","turned off");
        }

        // Layout is rounded to whole pixels, and a control that gets less room than it needs loses an edge.
        internal void CheckEdges(double scale)
        {
            var root=(UIElement)Content;Content=null;
            var sheet=new Grid{UseLayoutRounding=true};sheet.Children.Add(root);
            TextElement.SetFontFamily(sheet,Face);TextElement.SetFontSize(sheet,13);
            VisualTreeHelper.SetRootDpi(sheet,new DpiScale(scale,scale));
            Action<string> look=state=>{
                sheet.Measure(new Size(Width,Height));sheet.Arrange(new Rect(0,0,Width,Height));sheet.UpdateLayout();
                CheckWhole(sheet," cut at "+scale*100+" %: "+state);
            };
            foreach(int connection in new[]{0,7,3})foreach(int topic in new[]{0,1}){
                ProviderId=connection;SetMode(topic);look("connection "+connection+", topic "+topic);
            }
            StageItem(new Attachment{Name="sample.cs",Data="x"},false);look("attachment");RemoveAttachment();
            watch=new GameWatch("sample",false,0,()=>true,()=>true,()=>null,null);Controls();look("sharing");watch=null;
            Controls();syncRow.Visibility=Visibility.Visible;look("following the official app");
            handsFree=listening=true;Controls();look("call");handsFree=listening=false;
            ProviderId=5;look("voice-only connection");
            initializing=true;ProviderId=1;initializing=false;SetMode(0);look("key");
        }
        static void CheckWhole(DependencyObject part,string where)
        {
            var element=part as UIElement;
            if(element!=null&&!Shown(element))return;
            var control=part as Control;
            var clip=control==null?null:LayoutInformation.GetLayoutClip(control);
            if(clip!=null){
                var room=clip.Bounds;room.Inflate(.01,.01);
                Check(room.Contains(new Rect(control.RenderSize)),control.GetType().Name+where);
            }
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(part);i++)CheckWhole(VisualTreeHelper.GetChild(part,i),where);
        }
    }

    internal sealed partial class Desktop
    {
        // Menus only: no tray icon, window position or input devices.
        internal Desktop(Chat host){chat=host;actor=new Familiar(host.Body);hint=new Border{Child=Chat.Label("クリックで話す",12,"#343D67",true)};}
        internal void CheckMenus()
        {
            Action<bool,string> check=ChatLayoutTests.Check;
            Func<string,MenuItem> find=name=>ChatLayoutTests.Find(PetMenu(),name);
            string[] settings={"人格設定…","姿の設定…","声の設定…","お散歩の設定…"};
            check(find("設定").Items.OfType<MenuItem>().Select(item=>(string)item.Header).SequenceEqual(settings),"settings of the pet");
            check(find("しぐさ").Items.Count==8+Familiar.IdleActs.Length&&find("大きさ・位置").Items.Count==5,"gestures and position");
            check(find("ここで止まる")!=null==Roams&&find("Codex 音声連携")==null,"only what applies now");
            check(find("たまと話す")!=null&&find("おやつをあげる")!=null,"addressed by name");
            find("しぐさ").Items.OfType<MenuItem>().First(item=>(string)item.Header=="うなずく").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(mood=="nod","gesture from the menu");
            using(var tray=TrayMenu()){
                var names=new List<string>();
                foreach(Forms.ToolStripItem item in tray.Items)names.Add(item.Text);
                var group=(Forms.ToolStripMenuItem)tray.Items[names.IndexOf("設定")];
                check(group.DropDownItems.Cast<Forms.ToolStripItem>().Select(item=>item.Text).SequenceEqual(settings),"settings of the tray");
                check(names.Contains("たまを呼び戻す")&&names.Contains("通話を終了")&&names.Contains("終了"),"tray");
            }
            check(chat.ApplyLook(Look.Reo)&&find("れおと話す")!=null&&find("おやつをあげる")!=null&&
                find("しぐさ").Items.Count==8+Familiar.IdleActs.Length+Familiar.ReoActs.Length,"Reo has four additional gestures");
            using(var tray=TrayMenu())check(tray.Items[0].Text=="れおを呼び戻す","tray for Reo");
            check(chat.ApplyLook(Look.Cloud),"back to Tama");
        }

        // With the chat closed, the pet shows the call and can end it.
        internal void CheckCall()
        {
            Action<bool,string> check=ChatLayoutTests.Check;
            var caption=(TextBlock)hint.Child;
            Func<string,MenuItem> find=name=>ChatLayoutTests.Find(PetMenu(),name);
            chat.ShowInTaskbar=chat.ShowActivated=chat.Topmost=false;chat.Opacity=0;
            chat.Show();CloseChat(); // Earlier checks left news behind.
            ShowHint(1);check(ChatLayoutTests.Shown(hint)&&caption.Text=="クリックで話す","greeting");
            ShowHint(10);check(!ChatLayoutTests.Shown(hint),"greeting ends");
            check(find("たまと話す")!=null&&find("通話を終了")==null,"no call");

            chat.Show();chat.PretendCall();ShowHint(11);
            check(ChatOpen&&!ChatLayoutTests.Shown(hint)&&find("会話画面を閉じる")!=null&&find("通話を終了")!=null,"call with the chat open");
            ToggleChat();ShowHint(12);
            check(!ChatOpen&&chat.OnCall&&ChatLayoutTests.Shown(hint)&&caption.Text=="● 通話中","closing the chat keeps the call");
            ShowHint(1800);
            check(ChatLayoutTests.Shown(hint)&&((string)hint.ToolTip).Contains("通話を終了")&&find("会話画面を開く")!=null,"shown for as long as it lasts");
            find("通話を終了").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));ShowHint(1801);
            check(!chat.OnCall&&ChatLayoutTests.Shown(hint)&&caption.Text=="クリックで話す"&&hint.ToolTip==null,"ended from the menu");
            ShowHint(1811);check(!ChatLayoutTests.Shown(hint),"back to normal");

            chat.PretendCall();chat.EndCall("終了");ShowHint(1812);ShowHint(1900);
            check(ChatLayoutTests.Shown(hint)&&caption.Text=="通話が終了しました","a call that ended by itself stays until it is seen");
            chat.Show();ShowHint(1901);check(!ChatLayoutTests.Shown(hint)&&chat.News==null,"seen");

            chat.PretendCall();find("おやすみ").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            check(!chat.OnCall&&!ChatOpen&&mood=="sleep","good night ends the call");
            chat.Show();chat.PretendCall();Park();
            check(!chat.OnCall&&!ChatOpen,"no hidden call in the tray");
        }
    }
}
