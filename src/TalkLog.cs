using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace NagiDesk
{
    // Conversations that survive a restart. Like the notes, each connection and topic has its own
    // encrypted file. Writes leave the UI thread so a slow disk never holds up the animation.
    internal sealed class TalkLog
    {
        internal const int Lines=80;
        // An encrypted item may not exceed 1 MiB.
        const int Bytes=1000000;
        const string Hidden="（認証情報を非表示）";
        readonly string scope;
        readonly Action<string> failed;
        readonly object gate=new object();
        // Only the newest state of each conversation waits to be written.
        readonly Dictionary<string,string[]> waiting=new Dictionary<string,string[]>();
        bool writing;

        // Failures are reported from the writer's thread.
        internal TalkLog(string scope,Action<string> failed){this.scope=scope;this.failed=failed;}
        internal string Id(int provider,int mode){return scope+"-"+provider+"-"+mode;}

        // Null means that something is stored but cannot be read. It is left untouched.
        internal string[] Load(int provider,int mode)
        {
            try{
                string data=Notebook.LoadPrivate(Id(provider,mode));
                if(data.Length==0)return new string[0];
                var lines=new JavaScriptSerializer{MaxJsonLength=Bytes}.DeserializeObject(data) as object[];
                if(lines!=null&&lines.Length%2==0&&Array.TrueForAll(lines,line=>!String.IsNullOrEmpty(line as string))){
                    int extra=Math.Max(0,lines.Length-Lines);
                    var recent=new string[lines.Length-extra];Array.Copy(lines,extra,recent,0,recent.Length);
                    return recent;
                }
            }catch(ArgumentException){}
            catch(InvalidOperationException){}
            return null;
        }

        // An empty conversation deletes its file.
        internal void Save(int provider,int mode,List<string> lines)
        {
            var copy=lines.ToArray();
            lock(gate){
                waiting[Id(provider,mode)]=copy;
                if(writing)return;
                writing=true;
            }
            Task.Run((Action)Write);
        }
        void Write()
        {
            for(;;){
                string id=null;string[] lines=null;
                lock(gate){
                    foreach(var next in waiting){id=next.Key;lines=next.Value;break;}
                    if(id==null){writing=false;Monitor.PulseAll(gate);return;}
                    waiting.Remove(id);
                }
                try{Notebook.SavePrivate(id,Pack(lines));}
                catch(Exception e){failed(e is InvalidOperationException?e.Message:"");}
            }
        }
        static string Pack(string[] lines)
        {
            if(lines.Length==0)return "";
            var kept=new List<string>(lines);
            for(int i=0;i<kept.Count;i++)if(Brain.LooksLikeApiKey(kept[i]))kept[i]=Hidden;
            var json=new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};
            string data=json.Serialize(kept);
            while(Encoding.UTF8.GetByteCount(data)>Bytes&&kept.Count>2){
                kept.RemoveRange(0,2);data=json.Serialize(kept);
            }
            return data;
        }
        // Waits for the writes in progress when the app closes.
        internal bool Flush(int milliseconds)
        {
            var clock=Stopwatch.StartNew();
            lock(gate){
                while(writing){
                    int left=milliseconds-(int)clock.ElapsedMilliseconds;
                    if(left<=0)return false;
                    Monitor.Wait(gate,left);
                }
                return true;
            }
        }
    }

    internal sealed partial class Chat
    {
        TalkLog talks;
        // Read once when first shown. A conversation that cannot be read is held until it is reset.
        readonly bool[] opened=new bool[12],held=new bool[12];

        // Called by the desktop pet only. Previews and tests must never show or replace real conversations.
        internal void Remember(string scope="talk",Func<int,string,string,CancellationToken,Task<string>> judge=null)
        {
            this.judge=judge??AskJudge;
            talks=new TalkLog(scope,reason=>Dispatcher.BeginInvoke(DispatcherPriority.Normal,
                new Action(()=>Aside("会話を自動保存できませんでした。"+reason,true))));
            string news=OpenTalk();
            UpdateInfo();RenderHistory();
            if(news!=null&&!personalityUnreadable)SetStatus(news);
        }
        // Returns a line for the status bar when an earlier conversation was restored.
        string OpenTalk()
        {
            int n=Slot;
            if(talks==null||DemoMode||opened[n])return null;
            opened[n]=true;
            var saved=talks.Load(provider.SelectedIndex,mode);
            if(saved==null){held[n]=true;return null;}
            threads[n].AddRange(saved);
            return saved.Length==0?null:"前回の会話の続きです。消すときは「•••」の「この会話をリセット」から。";
        }
        // Whole exchanges only, so a restored conversation always continues with the user's turn.
        void SaveTalk()
        {
            if(talks==null||DemoMode||held[Slot]||History.Count%2!=0)return;
            talks.Save(provider.SelectedIndex,mode,History);
        }
        void ResetTalk()
        {
            Pause();entry.Clear();History.Clear();
            held[Slot]=false;SaveTalk();SetMode(mode);
        }
        // A quiet line below the conversation. It stays until the conversation is drawn again.
        void Aside(string text,bool error=false)
        {
            if(closing)return;
            var line=Label(text,12,error?"#AD4434":"#216258",true);
            Pad(line,2,2,2,6);lines.Children.Add(line);
            scroll.ScrollToEnd();
        }
    }
}
