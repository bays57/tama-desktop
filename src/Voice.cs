using System;
using System.Diagnostics;
using System.Globalization;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Windows.Threading;

namespace NagiDesk
{
    internal interface IVoice : IDisposable
    {
        double Mouth { get; }
        void Speak(string text, Action finished, Action<string> error);
        void Listen(Action<string> recognized, Action<string> error);
        void ListenAuto(Action<string> recognized, Action<string> error);
        void Stop();
    }

    internal interface ICottonWorker : IDisposable
    {
        void Prepare();
        void Speak(string text, Action<byte[]> chunk, Action done, Action<string> fail);
        void Cancel();
    }

    internal interface ICottonPlayer : IDisposable
    {
        double Mouth { get; }
        void Push(byte[] chunk);
        void End();
        void Pause();
        void Resume();
    }

    // All session state and user callbacks belong to the WPF dispatcher.
    internal sealed class Voice : IVoice
    {
        private const string InputError =
            "日本語の音声入力を開始できません。マイクの設定を確認するか、入力欄で Win + H をお試しください。";
        private const string OutputError =
            "読み上げができません。Windows の日本語音声と出力先を確認してください。";
        private const string NoSpeech =
            "聞き取れませんでした。もう一度話すか、入力欄で Win + H をお試しください。";
        private readonly Dispatcher dispatcher;
        private readonly Func<bool> cottonEnabled;
        private readonly Func<ICottonWorker> makeWorker;
        private readonly Func<Action,Action,Action<string>,ICottonPlayer> makePlayer;
        private ICottonWorker cotton;
        private ICottonPlayer playback;
        private Action<string> playbackError;
        private bool producing, releaseAfterSpeech;
        private SpeechRecognitionEngine listener;
        private SpeechSynthesizer speaker;
        private DispatcherTimer timeout;
        private long generation;
        private bool disposed, reo;
        private readonly Stopwatch visemeClock = new Stopwatch();
        private double aperture, nextAperture, duration;

        // Use the normal speaking animation until the voice provides timings.
        public double Mouth
        {
            get
            {
                if (playback != null) return playback.Mouth;
                if (!visemeClock.IsRunning) return -1;
                double elapsed = visemeClock.Elapsed.TotalSeconds;
                if (elapsed > duration + .18) return -1;
                double blend = Math.Min(.04, duration * .4);
                double u = Math.Max(0, Math.Min(1, 1 + (elapsed - duration) / blend));
                return aperture + (nextAperture - aperture) * u * u * (3 - 2 * u);
            }
        }

        // Approximate vertical opening for the SAPI viseme groups.
        private static double Opening(int viseme)
        {
            switch (viseme)
            {
                case 0: case 21: return 0; // silence, p/b/m
                case 1: case 2: case 9: case 11: return .95;
                case 3: case 4: case 8: case 10: return .72;
                case 5: case 6: case 7: case 12: return .44;
                case 15: case 18: return .11;
                default: return .25;
            }
        }

        public Voice(Dispatcher dispatcher)
            : this(dispatcher,null,null,
                (started,finished,error)=>new CottonPlayer(started,finished,error)) {}

        internal Voice(Dispatcher dispatcher, Func<bool> enabled, Func<ICottonWorker> worker,
            Func<Action,Action,Action<string>,ICottonPlayer> player)
        {
            if (dispatcher == null) throw new ArgumentNullException("dispatcher");
            this.dispatcher = dispatcher;
            cottonEnabled=enabled;makeWorker=worker;makePlayer=player;
        }

        internal void SetReo(bool value)
        {
            dispatcher.VerifyAccess();
            if(reo==value)return;
            Stop();
            ReleaseCotton();
            reo=value;
        }
        private bool UseLocal
        {
            get{return cottonEnabled!=null?cottonEnabled():reo?ReoSpeech.Enabled(false):CottonSettings.Enabled;}
        }
        private ICottonWorker Worker
        {
            get { if (cotton == null) cotton=makeWorker!=null?makeWorker():new CottonWorker(reo); return cotton; }
        }

        // Warming is optional. Speak retries any failed launch and reports errors there.
        internal void PrepareCotton()
        {
            dispatcher.VerifyAccess();
            if (disposed || playback != null) return;
            try { if (UseLocal) Worker.Prepare(); }
            catch (Exception) { ReleaseCotton(); }
        }

        internal void ReleaseCotton()
        {
            dispatcher.VerifyAccess();
            if (playback != null) { releaseAfterSpeech=true; return; }
            releaseAfterSpeech=false;
            var old=cotton;cotton=null;
            if (old!=null) try { old.Dispose(); } catch (Exception) {}
        }

        public void Speak(string text, Action finished, Action<string> error)
        {
            Speak(text,delegate{},finished,error);
        }

        internal void Speak(string text, Action started, Action finished, Action<string> error)
        {
            dispatcher.VerifyAccess();
            Stop();
            if (disposed) return;
            long id = generation;
            if (String.IsNullOrWhiteSpace(text))
            {
                Complete(id, finished);
                return;
            }

            bool enabled;
            try { enabled=UseLocal; }
            catch (Exception) {
                Complete(id,()=>error("読み上げの設定を確認できません。声の設定を開いてください。"));
                return;
            }
            if (enabled)
            {
                SpeakCotton(id,text,started,finished,error);
                return;
            }
            ReleaseCotton();
            try
            {
                speaker = new SpeechSynthesizer();
                string selected = null;
                foreach (InstalledVoice voice in speaker.GetInstalledVoices(CultureInfo.GetCultureInfo("ja-JP")))
                {
                    if (!voice.Enabled) continue;
                    selected = voice.VoiceInfo.Name;
                    if (voice.VoiceInfo.Id == "TTS_MS_JA-JP_HARUKA_11.0") break;
                }
                if (selected == null) throw new InvalidOperationException();
                speaker.SelectVoice(selected);
                speaker.SetOutputToDefaultAudioDevice();
                speaker.VisemeReached += delegate(object sender, VisemeReachedEventArgs e)
                {
                    if (e.Cancelled || e.Error != null) return;
                    int current = e.Viseme, next = e.NextViseme;
                    double seconds = e.Duration.TotalSeconds;
                    dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                    {
                        if (disposed || generation != id) return;
                        aperture = Opening(current);
                        nextAperture = Opening(next);
                        duration = seconds > 0 ? seconds : .085;
                        visemeClock.Restart();
                    }));
                };
                speaker.SpeakCompleted += delegate(object sender, SpeakCompletedEventArgs e)
                {
                    if (e.Cancelled || e.Error != null)
                        Complete(id, delegate { error(OutputError); });
                    else
                        Complete(id, finished);
                };
                if(reo)speaker.SpeakSsmlAsync(ReoSpeech.WindowsLine(text));
                else speaker.SpeakAsync(text);
                started();
            }
            catch (Exception)
            {
                Complete(id, delegate { error(OutputError); });
            }
        }

        private void SpeakCotton(long id,string text,Action started,Action finished,Action<string> error)
        {
            const string problem="音声を作れませんでした。声の設定で音声エンジンを確認してください。";
            const string output="音声を再生できません。Windows の出力先を確認してください。";
            if (Brain.LooksLikeApiKey(text)) {
                Complete(id,()=>error("API キーらしき文字列が含まれるため、読み上げを止めました。"));
                return;
            }
            // The worker may finish before the output device drains. Only the player's
            // completion advances the conversation, and late chunks never reach a new player.
            bool terminal=false, audible=false;
            Func<bool> active=()=>!disposed && generation==id && !terminal;
            Action<string> fail=delegate(string message) {
                if (!active()) return;
                terminal=true;
                Complete(id,()=>error(String.IsNullOrWhiteSpace(message)?problem:message));
            };
            try {
                playback=makePlayer(delegate {
                    if (!active() || audible) return;
                    audible=true;started();
                },delegate {
                    if (!active()) return;
                    terminal=true;Complete(id,finished);
                },fail);
                playbackError=fail;
                producing=true;
                Worker.Speak(text,delegate(byte[] chunk) {
                    if (!active() || !producing) return;
                    try { playback.Push(chunk); } catch (Exception) { fail(output); }
                },delegate {
                    if (!active() || !producing) return;
                    producing=false;
                    try { playback.End(); } catch (Exception) { fail(output); }
                },fail);
            } catch (Exception) { fail(problem); }
        }

        public bool SuspendPlayback()
        {
            if(playback!=null){
                try{playback.Pause();}catch(Exception){playbackError("音声を一時停止できませんでした。");}
                return true;
            }
            if(speaker==null)return false;
            try{speaker.Pause();return true;}catch{return false;}
        }
        public void ResumePlayback()
        {
            if(playback!=null){
                try{playback.Resume();}catch(Exception){playbackError("音声を再開できませんでした。");}
                return;
            }
            if(speaker!=null)try{speaker.Resume();}catch{}
        }
        public void Listen(Action<string> recognized, Action<string> error)
        {
            BeginListen(false, recognized, error);
        }

        public void ListenAuto(Action<string> recognized, Action<string> error)
        {
            BeginListen(true, recognized, error);
        }

        private void BeginListen(bool automatic, Action<string> recognized, Action<string> error)
        {
            dispatcher.VerifyAccess();
            Stop();
            if (disposed) return;
            long id = generation;
            try
            {
                RecognizerInfo selected = null;
                foreach (RecognizerInfo info in SpeechRecognitionEngine.InstalledRecognizers())
                {
                    if (info.Culture.Name != "ja-JP") continue;
                    selected = info;
                    if (info.Id == "MS-1041-80-DESK") break;
                }
                if (selected == null) throw new InvalidOperationException();
                listener = new SpeechRecognitionEngine(selected);
                listener.LoadGrammar(new DictationGrammar());
                listener.InitialSilenceTimeout = TimeSpan.FromSeconds(7);
                listener.BabbleTimeout = TimeSpan.FromSeconds(8);
                listener.EndSilenceTimeout = TimeSpan.FromMilliseconds(800);
                listener.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(1300);
                listener.RecognizeCompleted += delegate(object sender, RecognizeCompletedEventArgs e)
                {
                    if (e.Cancelled || e.Error != null)
                    {
                        Complete(id, delegate { error(InputError); });
                        return;
                    }
                    var recognition = e.Result;
                    string result = recognition == null ? null : recognition.Text;
                    bool uncertain = automatic && (recognition == null || !(recognition.Confidence >= .30f));
                    Complete(id, delegate
                    {
                        if (uncertain || String.IsNullOrWhiteSpace(result)) error(NoSpeech);
                        else recognized(result.Trim());
                    });
                };

                // Bound microphone use even if constant background noise prevents a speech end.
                timeout = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
                timeout.Interval = TimeSpan.FromSeconds(30);
                timeout.Tick += delegate { Complete(id, delegate { error(NoSpeech); }); };
                listener.SetInputToDefaultAudioDevice();
                timeout.Start();
                listener.RecognizeAsync(RecognizeMode.Single);
            }
            catch (Exception)
            {
                Complete(id, delegate { error(InputError); });
            }
        }

        private void Complete(long id, Action callback)
        {
            // Even synchronous errors and cancellation events are delivered on a later UI turn.
            dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
            {
                if (disposed || generation != id) return;
                Stop();
                if (callback != null) callback();
            }));
        }

        public void Stop()
        {
            dispatcher.VerifyAccess();
            ++generation;
            visemeClock.Reset();
            if(playback!=null){
                var old=playback;
                playback=null;playbackError=null;
                if(producing && cotton!=null)try{cotton.Cancel();}catch(Exception){releaseAfterSpeech=true;}
                producing=false;
                try{old.Dispose();}catch(Exception){}
            }
            if(releaseAfterSpeech)ReleaseCotton();
            if (timeout != null)
            {
                timeout.Stop();
                timeout = null;
            }
            if (listener != null)
            {
                SpeechRecognitionEngine old = listener;
                listener = null;
                // Unplugging a device can make cancellation fail. Still detach and dispose it.
                try { old.RecognizeAsyncCancel(); } catch (Exception) { }
                try { old.SetInputToNull(); } catch (Exception) { }
                try { old.Dispose(); } catch (Exception) { }
            }
            if (speaker != null)
            {
                SpeechSynthesizer old = speaker;
                speaker = null;
                try { old.SpeakAsyncCancelAll(); } catch (Exception) { }
                try { if(old.State==SynthesizerState.Paused)old.Resume(); } catch (Exception) { }
                try { old.Dispose(); } catch (Exception) { }
            }
        }

        public void Dispose()
        {
            dispatcher.VerifyAccess();
            disposed = true;
            Stop();
            ReleaseCotton();
        }
    }
}
