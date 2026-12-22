using System;
using System.Collections.Generic;

namespace NagiDesk
{
    // No RTC connection, worker process, audio device or saved preferences.
    // Drive caption arrival, synthesis and the last hardware buffer separately.
    internal static class DirectCottonTests
    {
        static void Check(bool yes,string label)
        {
            if(!yes)throw new InvalidOperationException("Direct K: "+label);
        }

        sealed class Request
        {
            internal string Text;
            internal Action<byte[]> Chunk;
            internal Action Done;
            internal Action<string> Fail;
            internal void Audio(byte mark)
            {
                var data=new byte[960];
                data[0]=mark;data[1]=48;
                Chunk(data);
            }
        }

        sealed class Worker : ICottonWorker
        {
            internal readonly List<Request> Calls=new List<Request>();
            internal Request Active;
            internal int Cancels,Disposals;
            public void Prepare(){}
            public void Speak(string text,Action<byte[]> chunk,Action done,Action<string> fail)
            {
                Check(Disposals==0&&Active==null,"overlapping requests or disposed worker");
                Active=new Request{Text=text,Chunk=chunk,Done=done,Fail=fail};
                Calls.Add(Active);
            }
            internal void Complete()
            {
                var current=Active;
                Active=null; // A completion callback may start the next phrase.
                current.Done();
            }
            public void Cancel(){Cancels++;Active=null;}
            public void Dispose(){Disposals++;Active=null;}
        }

        sealed class Player : ICottonPlayer
        {
            internal readonly Action Started,Drained;
            internal readonly Action<string> Fail;
            internal readonly List<byte> Audio=new List<byte>();
            internal bool Paused,Playing,Ended,Closed;
            internal Player(Action started,Action finished,Action<string> fail)
            {
                Started=started;Drained=finished;Fail=fail;
            }
            public double Mouth{get{return Closed ? -1 : Playing&&!Paused ? .67 : 0;}}
            public void Push(byte[] chunk)
            {
                Check(!Closed&&!Ended,"late PCM");
                Audio.Add(chunk[0]);StartReady();
            }
            void StartReady()
            {
                if(!Paused&&!Playing&&Audio.Count>0){Playing=true;Started();}
            }
            public void End()
            {
                Check(!Ended&&!Closed,"end exactly once");
                Ended=true;
                if(Audio.Count==0)Drained();
            }
            public void Pause(){Paused=true;}
            public void Resume(){Paused=false;StartReady();}
            public void Dispose(){Closed=true;Playing=false;}
        }

        sealed class Call : IDisposable
        {
            internal readonly Worker Worker=new Worker();
            internal readonly List<Player> Players=new List<Player>();
            internal readonly List<string> Errors=new List<string>();
            internal readonly DirectSpeech Speech;
            internal Player Current{get{return Players[Players.Count-1];}}
            internal Call()
            {
                Speech=new DirectSpeech(Worker,(start,finish,fail)=>{
                    Check(Players.Count==0||Current.Closed,"two active players");
                    var player=new Player(start,finish,fail);Players.Add(player);return player;
                },Errors.Add);
            }
            public void Dispose()
            {
                Speech.Dispose();Speech.Dispose();
                Check(Worker.Disposals==1&&Players.TrueForAll(p=>p.Closed),"cleanup exactly once");
            }
        }

        static void SerialAudio()
        {
            using(var c=new Call()){
                var s=c.Speech;var w=c.Worker;
                s.Push(true,"僕の話。",10);
                s.Push(false,"こんにちは。",100);
                Check(w.Calls.Count==1&&w.Active.Text=="こんにちは。","only assistant speech, no punctuation delay");
                var first=w.Active;
                s.Push(false,"またね。",110);
                Check(w.Calls.Count==1,"second sentence queued");
                first.Audio(1);w.Complete();
                Check(w.Calls.Count==2&&w.Active.Text=="またね。"&&c.Players.Count==1,"reuse one output for queued speech");
                var p=c.Current;
                first.Audio(99);first.Done();first.Fail("stale");
                Check(p.Audio.Count==1&&!p.Ended&&s.Mouth>.6&&c.Errors.Count==0,"previous ticket ignored");
                w.Active.Audio(2);w.Complete();
                Check(p.Ended&&!p.Closed&&p.Audio.Count==2&&p.Audio[1]==2,"finish synthesis before playback");
                s.Push(false,"次だよ。",260);
                Check(w.Calls.Count==2,"wait for final buffer");
                p.Drained();
                Check(p.Closed&&w.Calls.Count==3&&w.Active.Text=="次だよ。","resume queue after drain");
                w.Complete();
                Check(c.Current.Closed&&!s.Active&&s.Mouth==0&&c.Errors.Count==0,"empty synthesis ends silently");
            }
        }

        static void PauseAndInterrupt()
        {
            using(var c=new Call()){
                var s=c.Speech;var w=c.Worker;
                s.Push(false,"こんにちは。",100);
                var old=w.Active;var output=c.Current;
                s.PauseForVoice(150);old.Audio(1);
                Check(output.Paused&&!output.Playing&&s.Mouth==0,"hold during synthesis");
                s.Tick(1151);
                Check(!output.Paused&&s.Mouth>.6&&w.Cancels==0,"resume unconfirmed onset");
                s.PauseForVoice(1200);
                s.Push(true,"う",1220);s.Push(true,"ん",1260);
                Check(output.Paused&&s.Mouth==0,"hold a partial backchannel");
                s.Tick(1760);
                Check(!output.Paused&&s.Mouth>.6&&w.Cancels==0,"acknowledgement resumes");

                s.Push(false,"読まない文。途中",1810);
                s.Push(true,"ちょっと待って",2200);
                Check(w.Cancels==1&&output.Closed&&!s.Active&&s.Mouth==0,"substantive interruption");
                s.Push(false,"遅れた断片。",2250);
                s.Tick(3200);
                Check(w.Calls.Count==1&&!s.Active,"clear queued, partial and immediate trailing words");
                s.Push(false,"新しい返事。",3510);
                var next=w.Active;var newer=c.Current;
                Check(w.Calls.Count==2&&next.Text=="新しい返事。"&&newer!=output,"fresh turn");
                old.Audio(9);old.Done();old.Fail("old worker");
                output.Started();output.Drained();output.Fail("old player");
                Check(c.Errors.Count==0&&!newer.Closed&&!newer.Ended&&newer.Audio.Count==0,"isolate stale callbacks");
                next.Audio(2);w.Complete();
                Check(newer.Ended&&newer.Audio.Count==1&&newer.Audio[0]==2,"fresh playback");
                s.Push(true,"もう止めて",4200);
                Check(newer.Closed&&!s.Active&&w.Cancels==1,"interrupt while draining");
            }
        }

        static void DelayedPunctuation()
        {
            using(var c=new Call()){
                c.Speech.Push(true,"答えて",1000);
                c.Speech.Push(false,"おか",1110);
                c.Speech.Push(true,"。",1280);
                c.Speech.Push(false,"えり",1290);
                c.Speech.Push(false,"。",1360);
                c.Speech.Push(true,"　",1390);
                c.Speech.Push(true,"？",1400);
                Check(c.Worker.Calls.Count==1&&c.Worker.Active.Text=="おかえり。"&&c.Worker.Cancels==0,
                    "late user punctuation inside assistant transcript");
            }
        }

        static void JapanesePhrasing()
        {
            foreach(string line in new[]{"このステージ、どう思う？","僕だったら、宝箱をもう一つ隠すよ。",
                                         "「行く？」って聞いてみた。","うん……そうかも！？"}){
                using(var c=new Call()){
                    c.Speech.Push(false,line,0);
                    Check(c.Worker.Calls.Count==1&&c.Worker.Active.Text==line,"do not break complete sentences");
                    c.Worker.Complete();
                    Check(!c.Speech.Active,"no orphaned endings");
                }
            }
            using(var c=new Call()){
                c.Speech.Push(false,"次のステージは、",0);
                c.Speech.Tick(90);
                Check(c.Worker.Active.Text=="次のステージは、","live comma starts by the next tick");
                c.Speech.Push(false,"その先にね、",100);
                c.Speech.Push(false,"星があるよ。",200);
                c.Worker.Complete();
                Check(c.Worker.Active.Text=="その先にね、星があるよ。","keep queued context");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"このステージ、",10);c.Speech.Push(false,"どう思う？",25);c.Speech.Tick(80);
                Check(c.Worker.Active.Text=="このステージ、どう思う？","closely spaced caption deltas share a contour");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"こんにちは",10);c.Speech.Tick(370);
                Check(c.Worker.Active.Text=="こんにちは","no delay after a greeting");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"スコアは10,",10);
                Check(c.Worker.Calls.Count==0,"avoid splitting in a number");
                c.Speech.Push(false,"000点だよ。",170);
                Check(c.Worker.Active.Text=="スコアは10,000点だよ。","retain numeric value");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"大丈夫",100);c.Speech.Tick(500);
                Check(c.Worker.Calls.Count==0,"possible question waits briefly");
                c.Speech.Push(false,"？",550);
                Check(c.Worker.Active.Text=="大丈夫？","speak immediately with late question mark");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"風の音が",10);c.Speech.Tick(400);
                Check(c.Worker.Calls.Count==0,"avoid pause after a particle");
                c.Speech.Push(false,"聞こえるね。",465);
                Check(c.Worker.Active.Text=="風の音が聞こえるね。","join a delayed predicate");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"僕も",10);c.Speech.Tick(520);
                Check(c.Worker.Active.Text=="僕も","bounded fallback for an incomplete utterance");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"僕も",10);c.Speech.FinishText();
                Check(c.Worker.Active.Text=="僕も","explicit end wins over grammar");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"これは",10);c.Speech.Tick(400);
                c.Speech.Push(true,"やっぱり待って",401);c.Speech.Tick(1200);
                Check(!c.Speech.Active&&c.Worker.Calls.Count==0,"interruption clears deferred text");
            }
        }

        static void EndAndCancel()
        {
            using(var c=new Call()){
                var s=c.Speech;var w=c.Worker;
                s.Push(false,"…！？",10);
                s.Push(false,"おか",100);s.Push(false,"えり",250);
                s.Tick(400);
                Check(w.Calls.Count==0,"partial text held");
                s.Tick(750);s.Tick(820);
                Check(w.Calls.Count==1&&w.Active.Text=="おかえり","silence flushes unpunctuated tail once");
                var old=w.Active;
                old.Audio(1);
                s.Dispose();s.Dispose();
                s.Push(false,"無効。",1000);s.PauseForVoice(1020);s.Tick(2500);
                old.Audio(2);old.Done();old.Fail("old");
                Check(w.Calls.Count==1&&w.Cancels==1&&c.Current.Closed&&c.Errors.Count==0,"late input after disposal");
            }
            using(var c=new Call()){
                c.Speech.Push(false,"やあ",50);
                c.Speech.FinishText();c.Speech.FinishText();
                Check(c.Worker.Calls.Count==1&&c.Worker.Active.Text=="やあ","explicit transcript end");
            }
        }

        static void Failures()
        {
            foreach(bool driver in new[]{false,true}){
                using(var c=new Call()){
                    c.Speech.Push(false,"音声。",100);
                    var job=c.Worker.Active;var p=c.Current;
                    job.Audio(1);
                    if(driver)p.Fail("出力エラー");else job.Fail("合成エラー");
                    p.Fail("duplicate");job.Fail("duplicate");c.Speech.Push(false,"続き。",200);
                    Check(c.Errors.Count==1&&c.Errors[0]==(driver?"出力エラー":"合成エラー")
                        &&p.Closed&&c.Worker.Calls.Count==1&&!c.Speech.Active,"fail once without fallback");
                }
            }
            using(var c=new Call()){
                c.Speech.Push(false,"sk-" + "proj-EXAMPLE0123456789。",0);
                Check(c.Worker.Calls.Count==0&&c.Errors.Count==1,"credentials never synthesized");
            }
        }

        [STAThread]
        static int Main()
        {
            try{
                SerialAudio();PauseAndInterrupt();DelayedPunctuation();JapanesePhrasing();EndAndCancel();Failures();
                Console.WriteLine("PASS: direct K utterance order, drain, pause, interruption and stale callbacks (no devices).");
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
