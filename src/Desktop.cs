using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace NagiDesk
{
    internal sealed partial class Desktop : Window
    {
        const double StandardSize=276, MinSize=148, MaxSize=480, HintHeight=34;
        readonly Grid pet=new Grid{Background=Brushes.Transparent,Focusable=true,FocusVisualStyle=null};
        Familiar actor;
        readonly Border hint;
        readonly Chat chat;
        readonly MotionClock timer=new MotionClock();
        double smoothUntil;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Forms.NotifyIcon tray;
        System.Drawing.Icon icon;
        readonly string layoutPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NagiDesk","layout-v1.txt");
        readonly Size chatSize;
        double since, until, last, x,y, initialLeft,initialTop, seenTime, saveAt;
        double preferredSize=StandardSize, homeX=1, homeY=1;
        string homeMonitor="";
        Point first;
        bool held,dragging,quitting,mirrored;
        string mood="idle";
        int showing;
        double snackAt=-1;
        bool Eating {get{return snackAt>=0;}}
        public string Mood { get {return Eating?"snack":mood;} }
        public Desktop(bool selectStar=false)
        {
            Title="たま  •  デスクトップの相棒";
            Width=StandardSize;Height=Width+HintHeight;WindowStyle=WindowStyle.None;AllowsTransparency=true;
            Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;ShowActivated=false;
            ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.Manual;
            var root=new Grid();
            root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(HintHeight)});
            root.RowDefinitions.Add(new RowDefinition());
            hint=new Border {Background=Chat.B("#FFFEF8"),BorderBrush=Chat.B("#CBC9DA"),BorderThickness=new Thickness(1),
                Padding=new Thickness(13,4,13,4),CornerRadius=new CornerRadius(15),HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Child=Chat.Label("クリックで話す",12,"#343D67",true)};
            hint.MouseLeftButtonDown+=delegate{ ToggleChat(); };
            hint.MouseRightButtonUp+=delegate(object o,MouseButtonEventArgs e){ShowMenu();e.Handled=true;};
            hint.Cursor=Cursors.Hand; root.Children.Add(hint);Grid.SetRow(pet,1);root.Children.Add(pet);Content=root;
            var work=SystemParameters.WorkArea;
            Left=work.Right-Width-22; Top=work.Bottom-Height-14;
            pet.Cursor=Cursors.Hand;
            pet.ToolTip="クリックで会話  •  ドラッグで移動\n上にスクロールで拡大、下で縮小  •  右クリックでメニュー";
            ToolTipService.SetInitialShowDelay(pet,1500);
            chat=new Chat(Motion);
            chat.Remember();
            if(selectStar)chat.ApplyLook(Look.Cloud);
            chat.RoamChanged+=SetRoam;
            actor=new Familiar(chat.Body);
            chat.LookChanged+=ChangeAppearance;
            chatSize=new Size(chat.Width,chat.Height);
            // Route pointer events through the pet instead of ray-casting the animated mesh.
            actor.IsHitTestVisible=false;
            pet.Children.Add(actor);Motion("nod");
            ReadLayout();
            SourceInitialized+=delegate{PlacePet(false);AttachWheel();};
            chat.RequestHide+=delegate{CloseChat();};
            chat.RequestQuit+=delegate{Quit();};
            icon=AppIcon.For(chat.Body).Tray();
            tray=new Forms.NotifyIcon{Icon=icon,Text="たま 1.10.10  •  左クリックで呼び戻す",Visible=true};
            chat.LookChanged+=delegate(Look look){
                var old=icon;tray.Icon=icon=AppIcon.For(look).Tray();old.Dispose();
            };
            tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs ev) {
                if(ev.Button==Forms.MouseButtons.Left)Recall();
            };
            tray.ContextMenuStrip=TrayMenu();
            pet.MouseRightButtonUp+=delegate(object o,MouseButtonEventArgs e){if(!held)ShowMenu();e.Handled=true;};
            pet.MouseLeftButtonDown+=delegate{
                pet.Focus();
                first=MousePoint();initialLeft=Left;initialTop=Top;dragging=false;held=pet.CaptureMouse();};
            pet.LostMouseCapture+=delegate{if(held)EndDrag(false);};
            pet.MouseMove+=delegate{
                if(!held)return;
                if(Mouse.LeftButton!=MouseButtonState.Pressed){EndDrag(false);return;}
                Vector d=MousePoint()-first;
                if(!dragging && d.Length<4)return;
                dragging=true;Left=initialLeft+d.X; Top=initialTop+d.Y;
                if(chat.IsVisible)MoveChat(WorkArea(PetScreen()));
            };
            pet.MouseLeftButtonUp+=delegate{EndDrag(true);};
            KeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.Escape&&held){
                    Left=initialLeft;Top=initialTop;EndDrag(false);
                }
                else if(e.Key==Key.Escape)CloseChat();
                else if(!held&&!e.IsRepeat&&(e.Key==Key.Enter||e.Key==Key.Space))OpenChat();
                else return;
                e.Handled=true;
            };
            until=2.2;
            timer.Tick+=OnTick;
            Loaded+=delegate{StartFrames();};
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
            SystemParameters.StaticPropertyChanged+=WorkAreaChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch+=SessionChanged;
            Closed+=delegate{
                quitting=true;timer.Stop();
                Microsoft.Win32.SystemEvents.SessionSwitch-=SessionChanged;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;
                SystemParameters.StaticPropertyChanged-=WorkAreaChanged;
                FlushLayout();chat.Finish();
                tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();icon.Dispose();
                Application.Current.Shutdown();
            };
        }
        internal void ShowPersonality(){OpenChat();chat.OpenPersonality();}
        internal void ShowLooks(){OpenChat();chat.OpenLooks();}
        void ChangeAppearance(Look look){
            snackAt=-1;
            planner.Reset(1);
            var next=new Familiar(look){IsHitTestVisible=false};
            if(mirrored)next.Mirror();
            pet.Children.Remove(actor);actor=next;pet.Children.Add(next);
            if(mood=="idle"||Familiar.ReoDuration(mood)>0)Motion("nod");
        }
        internal void ShowVoiceSettings(){OpenChat();chat.OpenVoiceSettings();}
        Forms.ContextMenuStrip TrayMenu()
        {
            var menu=new Forms.ContextMenuStrip();
            var recall=menu.Items.Add(chat.Body.Who+"を呼び戻す",null,delegate{Recall();});
            menu.Items.Add("会話を開く",null,delegate{RecallChat();});
            var end=menu.Items.Add("通話を終了",null,delegate{chat.Pause();});
            var settings=new Forms.ToolStripMenuItem("設定");menu.Items.Add(settings);
            var character=settings.DropDownItems.Add("人格設定…",null,delegate{ShowPersonality();});
            settings.DropDownItems.Add("姿の設定…",null,delegate{ShowLooks();});
            settings.DropDownItems.Add("声の設定…",null,delegate{ShowVoiceSettings();});
            var roam=settings.DropDownItems.Add("お散歩の設定…",null,delegate{ShowRoam();});
            var stop=menu.Items.Add("移動を止めて定位置に戻す",null,delegate{chat.ReturnHome();});
            var unlink=menu.Items.Add("Codex 音声連携を解除",null,delegate{chat.StopLink();});
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("トレイにしまう",null,delegate{Park();});
            menu.Items.Add("終了",null,delegate{Quit();});
            menu.Opening+=delegate{
                recall.Text=chat.Body.Who+"を呼び戻す";
                character.Enabled=chat.CanEditPersonality;roam.Enabled=chat.ReadyToMove;
                stop.Visible=Roams;unlink.Visible=chat.Sync.Active;end.Visible=chat.OnCall;
                menuOpen=true;
            };
            menu.Closed+=delegate{menuOpen=false;};
            return menu;
        }
        bool Roams{get{return !chat.DragonLook&&chat.WalkMode!=RoamMode.Stay;}}
        ContextMenu PetMenu()
        {
            var menu=Menus.Create();
            menu.Items.Add(Menus.Item(ChatOpen?"会話画面を閉じる":chat.OnCall?"会話画面を開く":chat.Body.Who+"と話す",ToggleChat));
            if(chat.OnCall)menu.Items.Add(Menus.Item("通話を終了",chat.Pause));
            if(!chat.DragonLook)menu.Items.Add(Menus.Item("おやつをあげる",delegate{Motion("snack");},!Eating));
            menu.Items.Add(ActMenu());
            menu.Items.Add(Menus.Item(mood=="sleep"?"起こす":"おやすみ",delegate{bool waking=mood=="sleep";chat.StopLink();chat.Pause();CloseChat();Motion(waking?"nod":"sleep");}));
            if(Roams)menu.Items.Add(Menus.Item("ここで止まる",delegate{chat.ApplyRoam(RoamMode.Stay,false);}));
            if(chat.Sync.Active)menu.Items.Add(Menus.Item("Codex 音声連携を解除",chat.StopLink));
            menu.Items.Add(Menus.Line());
            menu.Items.Add(Menus.Group("設定",
                Menus.Item("人格設定…",ShowPersonality,chat.CanEditPersonality),
                Menus.Item("姿の設定…",ShowLooks),
                Menus.Item("声の設定…",ShowVoiceSettings),
                chat.DragonLook?null:Menus.Item("お散歩の設定…",ShowRoam,chat.ReadyToMove)));
            var larger=Menus.Item("大きくする",delegate{ResizePet(Width+38);});
            var smaller=Menus.Item("小さくする",delegate{ResizePet(Width-38);});
            larger.StaysOpenOnClick=smaller.StaysOpenOnClick=true;
            menu.Items.Add(Menus.Group("大きさ・位置",larger,smaller,
                Menus.Toggle("常に最前面に表示",delegate{Topmost=!Topmost;chat.Topmost=Topmost;QueueSave();},Topmost),
                chat.DragonLook?null:Menus.Item("定位置に戻す",chat.ReturnHome),
                Menus.Item("初期配置に戻す",ResetLayout)));
            menu.Items.Add(Menus.Line());
            menu.Items.Add(Menus.Item("トレイにしまう",Park));
            menu.Items.Add(Menus.Item("終了",Quit));
            return menu;
        }
        MenuItem ActMenu()
        {
            var acts=new System.Collections.Generic.List<Control>();
            Action<string,string> add=delegate(string name,string act){acts.Add(Menus.Item(name,delegate{Motion(act);}));};
            if(chat.Body==Look.Reo)
                for(int i=0;i<Familiar.ReoActs.Length;i++)add(Familiar.ReoNames[i],Familiar.ReoActs[i]);
            add("嬉しい顔","happy");add("考える顔","thinkpose");add("うなずく","nod");add(chat.Body==Look.Reo?"宙を飛ぶ":"羽ばたく","fly");add("一回転","spin");
            if(!chat.DragonLook){
                add("手を振る","wave");add("のびをする","stretch");add("ぴょんと跳ねる","bounce");
                for(int i=0;i<Familiar.IdleActs.Length;i++)add(Familiar.IdleNames[i],Familiar.IdleActs[i]);
            }
            return Menus.Group("しぐさ",acts.ToArray());
        }
        void ShowMenu()
        {
            var menu=PetMenu();
            menuOpen=true;menu.Closed+=delegate{menuOpen=false;};
            menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;menu.IsOpen=true;
        }
        double Dpi()
        {
            var source=PresentationSource.FromVisual(this);
            if(source!=null&&source.CompositionTarget!=null)return source.CompositionTarget.TransformToDevice.M11;
            return Forms.Screen.PrimaryScreen.WorkingArea.Width/Math.Max(1,SystemParameters.WorkArea.Width);
        }
        Point MousePoint()
        {
            var p=Forms.Cursor.Position; double scale=Dpi();return new Point(p.X/scale,p.Y/scale);
        }
        // Only deliberate edits update the saved layout. A tray recall or missing
        // monitor never replaces the user's preferred position.
        void ReadLayout()
        {
            if(!Path.IsPathRooted(layoutPath))return;
            try{
                var file=new FileInfo(layoutPath);
                if(!file.Exists||file.Length>1024)return;
                var fields=File.ReadAllLines(layoutPath);
                double size,u,v;bool flip,front;
                if(fields.Length!=6||!Number(fields[0],MinSize,MaxSize,out size)||
                   !Number(fields[1],0,1,out u)||!Number(fields[2],0,1,out v)||
                   !bool.TryParse(fields[3],out flip)||!bool.TryParse(fields[4],out front))return;
                preferredSize=size;homeX=u;homeY=v;homeMonitor=fields[5];
                mirrored=flip;if(mirrored)actor.Mirror();
                chat.Topmost=Topmost=front;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        static bool Number(string text,double low,double high,out double value)
        {
            return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&value>=low&&value<=high;
        }
        void QueueSave(){saveAt=clock.Elapsed.TotalSeconds+.35;}
        void FlushLayout()
        {
            if(saveAt==0)return;
            saveAt=0;
            if(!Path.IsPathRooted(layoutPath))return;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(layoutPath));
                var inv=CultureInfo.InvariantCulture;
                File.WriteAllLines(layoutPath,new[]{preferredSize.ToString("R",inv),homeX.ToString("R",inv),
                    homeY.ToString("R",inv),mirrored.ToString(),Topmost.ToString(),homeMonitor});
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        void ResetLayout()
        {
            planner.Reset(4);
            saveAt=0;preferredSize=StandardSize;homeMonitor="";homeX=homeY=1;
            if(actor.FacingRight)actor.Mirror();
            mirrored=false;
            chat.Topmost=Topmost=true;
            PlacePet(true);
            if(!Path.IsPathRooted(layoutPath))return;
            try{if(File.Exists(layoutPath))File.Delete(layoutPath);}
            catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        Forms.Screen PetScreen()
        {
            double scale=Dpi();
            return Forms.Screen.FromPoint(new System.Drawing.Point(
                (int)((Left+Width*.5)*scale),(int)((Top+Height*.5)*scale)));
        }
        Rect WorkArea(Forms.Screen screen)
        {
            double scale=Dpi();var r=screen.WorkingArea;
            return new Rect(r.Left/scale,r.Top/scale,r.Width/scale,r.Height/scale);
        }
        static double Clamp(double value,double low,double high){return Math.Max(low,Math.Min(high,value));}
        void SetDimensions(Rect area)
        {
            Width=Math.Max(1,Math.Min(preferredSize,Math.Min(area.Width,area.Height-HintHeight)));
            Height=Width+HintHeight;
        }
        void PlacePet(bool corner)
        {
            Forms.Screen target=null;
            if(!corner&&homeMonitor.Length!=0)
                foreach(var screen in Forms.Screen.AllScreens)
                    if(screen.DeviceName==homeMonitor){target=screen;break;}
            var area=WorkArea(target??Forms.Screen.PrimaryScreen);
            SetDimensions(area);
            Left=target==null?Math.Max(area.Left,area.Right-Width-22):area.Left+homeX*(area.Width-Width);
            Top=target==null?Math.Max(area.Top,area.Bottom-Height-14):area.Top+homeY*(area.Height-Height);
            if(chat.IsVisible)MoveChat(area);
        }
        void FitOnScreen(Forms.Screen screen,bool remember)
        {
            var a=WorkArea(screen);
            SetDimensions(a);
            Left=Clamp(Left,a.Left,a.Right-Width);
            Top=Clamp(Top,a.Top,a.Bottom-Height);
            if(remember){
                homeMonitor=screen.DeviceName;
                // Relative coordinates preserve edge alignment when resolution or DPI changes.
                homeX=Clamp((Left-a.Left)/Math.Max(1,a.Width-Width),0,1);
                homeY=Clamp((Top-a.Top)/Math.Max(1,a.Height-Height),0,1);
                QueueSave();
            }
            if(chat.IsVisible)MoveChat(a);
        }
        void DisplayChanged(object sender,EventArgs e)
        {
            if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(delegate{
                if(!quitting&&!held&&IsVisible){planner.Reset(1);FitOnScreen(PetScreen(),false);}
            }));
        }
        void WorkAreaChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e)
        {
            if(e.PropertyName=="WorkArea")DisplayChanged(sender,e);
        }
        // The caller has left. With the chat closed, a call would otherwise listen on for up to half an hour.
        void SessionChanged(object sender,Microsoft.Win32.SessionSwitchEventArgs e)
        {
            if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock&&!Dispatcher.HasShutdownStarted)
                Dispatcher.BeginInvoke(new Action(delegate{if(!quitting)chat.EndCall("画面をロックしたので、通話を終了しました。");}));
        }
        void EndDrag(bool released)
        {
            if(!held)return;
            held=false;
            if(pet.IsMouseCaptured)pet.ReleaseMouseCapture();
            if(dragging){planner.Reset(4);FitOnScreen(PetScreen(),released);}
            else if(released)ToggleChat();
            dragging=false;
        }
        // Only this layered window receives the wheel. Reading the message
        // here also works when another window owns keyboard focus.
        const int WheelMessage=0x020A;
        int wheelRemainder;
        void AttachWheel()
        {
            var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source.AddHook(PetWheelMessage);
            pet.MouseLeave+=delegate{wheelRemainder=0;};
        }
        IntPtr PetWheelMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            if(message!=WheelMessage||handled||!pet.IsVisible)return IntPtr.Zero;
            long xy=lParam.ToInt64();
            var screenPoint=new Point(unchecked((short)xy),unchecked((short)(xy>>16)));
            int delta=unchecked((short)(wParam.ToInt64()>>16));
            handled=ScrollPet(delta,pet.PointFromScreen(screenPoint));
            return IntPtr.Zero;
        }
        bool ScrollPet(int delta,Point at)
        {
            if(delta==0||held||dragging||menuOpen||quitting||!IsEnabled||
                at.X<0||at.Y<0||at.X>=Width||at.Y>=Width)return false;
            // A wheel notch is 120 units. Retain sub-DIP trackpad movement
            // across messages, and allow multiple notches in one message.
            const int unitsPerDip=120/20;
            if((delta>0&&Width>=MaxSize)||(delta<0&&Width<=MinSize)){
                wheelRemainder=0;
                return true;
            }
            wheelRemainder+=delta;
            int change=wheelRemainder/unitsPerDip;
            wheelRemainder%=unitsPerDip;
            if(change!=0){
                ResizePet(Width+change,at.X/Width,at.Y/Width);
                if(Width<=MinSize||Width>=MaxSize)wheelRemainder=0;
            }
            return true;
        }
        void ResizePet(double size,double anchorX=.5,double anchorY=1)
        {
            var screen=PetScreen();
            double n=Clamp(size,MinSize,MaxSize);
            if(n==preferredSize)return;
            preferredSize=n;
            planner.Reset(2);
            Left+=(Width-n)*anchorX;Top+=(Width-n)*anchorY;
            bool roaming=chat.WalkMode!=RoamMode.Stay&&!chat.DragonLook;
            FitOnScreen(screen,!roaming);
            if(roaming)QueueSave();
        }
        void MoveChat(Rect a)
        {
            chat.Width=Math.Min(chatSize.Width,a.Width);
            chat.Height=Math.Min(chatSize.Height,a.Height);
            double left=Left-a.Left,right=a.Right-Left-Width;
            double px=left>=right?Left-chat.Width+10:Left+Width-10;
            double py=Top+Height-chat.Height+10;
            if(Math.Max(left,right)<chat.Width-10){
                if(Top-a.Top>=chat.Height-10)py=Top-chat.Height+10;
                else if(a.Bottom-Top-Height>=chat.Height-10)py=Top+Height-10;
            }
            chat.Left=Clamp(px,a.Left,a.Right-chat.Width);
            chat.Top=Clamp(py,a.Top,a.Bottom-chat.Height);
        }
        void StartFrames(){
            last=clock.Elapsed.TotalSeconds;
            timer.Start();
        }
        // Zero means use the display clock. Let a landing or the last part
        // of a glance settle before returning to the low-power idle timer.
        int FrameInterval(double now,bool linkedMotion,bool gaze){
            if(mood=="sleep")return 155;
            if(!IsEnabled)return 80;
            if(Eating||planner.Flying||actor.InIdleGesture||held||dragging||linkedMotion||gaze||
               (mood!="idle"&&mood!="listen"&&mood!="think")){
                smoothUntil=now+.36;
                return 0;
            }
            if(now<smoothUntil)return 0;
            if(chat.Sync.Active||mood!="idle")return 33;
            return chat.DragonLook?82:40;
        }
        void FinishSnack(double now){
            if(Eating&&now-snackAt>=Familiar.SnackDuration)snackAt=-1;
        }
        void OnTick(object sender,EventArgs ev)
        {
            if(!IsVisible)return;
            double t=clock.Elapsed.TotalSeconds;
            FinishSnack(t);
            if(saveAt>0&&t>=saveAt)FlushLayout();
            if(t>until&&until>0)Motion(chat.Pose);
            var sync=chat.Sync;
            if(sync.Active)chat.TickLink();
            ShowHint(t);
            var p=MousePoint();
            AdvanceRoam(p,t);
            double dx=Bound((p.X-Left-Width/2)/325)-x,dy=Bound((p.Y-Top-Height*.45)/275)-y;
            bool speech=sync.Active&&(sync.Previewing||sync.Pose.State=="voicing"||sync.Pose.State=="settling");
            timer.SetInterval(FrameInterval(t,speech,Math.Abs(dx)+Math.Abs(dy)>.055));
            double weight=1-Math.Exp(-Math.Max(0,t-last)*7.4);last=t;
            x+=dx*weight;y+=dy*weight;
            if(Eating)
                actor.Animate(t,x,y,"snack",t-snackAt,speech?sync.Pose.Mouth:chat.Mouth);
            else if(sync.Active&&(mood=="idle"||sync.Previewing))
                actor.Animate(t,x,y,sync.Pose.State,sync.Pose.Age,sync.Pose.Mouth);
            else actor.Animate(t,x,y,mood=="speak"&&chat.Mouth>=0?"voicing":mood,t-since,chat.Mouth);
        }
        // The label over the pet. While the chat is closed it stays there for a call, because nothing else shows
        // that the microphone is on, and for news. Anything else is shown for a moment.
        void ShowHint(double t)
        {
            const int Link=1,News=2,Call=3;
            var sync=chat.Sync;
            string call=chat.CallLabel,news=chat.News;
            int now=call!=null?Call:news!=null?News:sync.Active?Link:0;
            var caption=(TextBlock)hint.Child;
            if(now!=showing){
                showing=now;
                hint.Background=Chat.B(now==Call?"#E3F1EC":"#FFFEF8");hint.BorderBrush=Chat.B(now==Call?"#8FBFB0":"#CBC9DA");
                caption.Foreground=Chat.B(now==Call?"#216258":"#343D67");
                hint.Visibility=Visibility.Visible;seenTime=t;
            }
            string label=call??news??(!sync.Active?"クリックで話す":sync.Enabled&&!sync.Connected?"Codex 音声待ち":"Codex 連携中");
            if(caption.Text!=label)caption.Text=label;
            string tip=now==Call?"クリックで会話画面を開く\n右クリックで通話を終了":now==News?"クリックで会話画面を開く":
                sync.Enabled?sync.Status+"　·　右クリックで解除":null;
            if((hint.ToolTip as string)!=tip)hint.ToolTip=tip;
            string place=now==Call?"たま 1.10.10  •  通話中":sync.Active?"たま 1.10.10  •  Codex 音声連携中":"たま 1.10.10  •  左クリックで呼び戻す";
            if(tray!=null&&tray.Text!=place)tray.Text=place;
            if(ChatOpen||now<News&&t-seenTime>9)hint.Visibility=Visibility.Hidden;
            else if(now>=News)hint.Visibility=Visibility.Visible;
        }
        static double Bound(double q){return Math.Max(-1,Math.Min(q,1));}
        public void Motion(string state)
        {
            if(quitting)return;
            if(Familiar.ReoDuration(state)>0&&chat.Body!=Look.Reo)return;
            double now=clock.Elapsed.TotalSeconds;
            // Direct calls can change speaker several times within a single pose.
            // The live mouth still follows audio independently of the gesture.
            if((state=="listen"||state=="speak")&&now<until&&Familiar.ReoDuration(mood)>0&&chat.OnCall)return;
            // A voice call can alternate between listening and speaking during
            // a bite. Leave that state and the audio session running underneath.
            if(state=="snack"){
                if(chat.DragonLook||Eating)return;
                if(mood!="speak"&&mood!="listen"&&mood!="think")Motion("idle");
                snackAt=now;
                planner.Pause();
                timer.SetInterval(0);
                return;
            }
            if(state!="idle"&&state!="listen"&&state!="speak"&&state!="think"&&state!="chat")
                snackAt=-1;
            since=now;mood=state;
            if(state!="sleep"&&state!="idle")timer.SetInterval(0);
            double span=state=="happy"||state=="thinkpose"?3.8:state=="nod"?1.7:state=="fly"?2.6:state=="spin"?1.86:state=="chat"?1.7:
                state=="wave"?2.55:state=="stretch"?3.45:state=="bounce"?2.12:Familiar.ActDuration(state);
            if(state=="chat")mood="speak";
            until=span==0?0:now+span;
        }
        public void Recall()
        {
            if(quitting)return;
            EndDrag(false);planner.Reset(5);PlacePet(true);
            if(!IsVisible)Show();
            StartFrames();Activate();pet.Focus();if(!chat.OnCall)Motion("nod");hint.Visibility=ChatOpen?Visibility.Hidden:Visibility.Visible;
            seenTime=clock.Elapsed.TotalSeconds;
        }
        internal void RecallChat(){if(!quitting){Recall();OpenChat();}}
        internal void OpenLinked(){OpenChat();chat.EnableLink();}
        // Out of sight, nothing would show that a call goes on.
        void Park(){snackAt=-1;EndDrag(false);FlushLayout();chat.StopLink();chat.Pause();CloseChat();Hide();timer.Stop();}
        bool ChatOpen{get{return chat.IsVisible&&chat.WindowState!=WindowState.Minimized;}}
        void ToggleChat(){if(ChatOpen)CloseChat();else OpenChat();}
        public void OpenChat()
        {
            if(quitting)return;
            if(!IsVisible)Recall();
            hint.Visibility=Visibility.Hidden;
            MoveChat(WorkArea(PetScreen()));
            if(chat.WindowState==WindowState.Minimized)chat.WindowState=WindowState.Normal;
            if(!chat.IsVisible){if(!chat.OnCall)Motion("nod");chat.Topmost=Topmost;chat.Show();}
            chat.Activate();
            Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(chat.FocusEntry));
        }
        void CloseChat()
        {
            if(chat.IsVisible)chat.Hide();
        }
        public void Quit(){if(!quitting)Close();}
    }
}
