using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace NagiDesk
{
    // Optional synthetic, in-memory WebRTC auditions. No audio device is opened
    // by this harness. Neither launching Tama nor running offline tests calls it.
    internal static class PrepareVoices
    {
        const string Original = "glimmer";
        static volatile bool stopAfterSample;

        static void Report(string format, params object[] args)
        {
            // A closed output pipe must not interrupt account restoration.
            try { Console.WriteLine(String.Format(CultureInfo.InvariantCulture, format, args)); }
            catch (IOException) {} catch (ObjectDisposedException) {}
        }

        static string Failure(Exception ex)
        {
            if (ex is OperationCanceledException) return "canceled";
            if (ex is TimeoutException) return "timeout";
            if (ex is InvalidDataException) return "invalid PCM or cache mismatch";
            if (ex is IOException) return "storage or transport";
            if (ex.Message.StartsWith("試聴の台詞")) return "caption mismatch";
            if (ex.Message.StartsWith("試聴の音声")) return "no audio";
            if (ex is InvalidOperationException) return "operation rejected";
            return "unavailable";
        }

        // Median F0 of reasonably periodic 40 ms windows. This is an estimate
        // for listening-test diagnostics, not a voice identity check.
        static string Pitch(short[] pcm)
        {
            const int window = 960, minLag = 48, maxLag = 320;
            var estimates = new List<double>();
            var corr = new double[maxLag + 2];
            for (int start = 0; start+window <= pcm.Length; start += window/2)
            {
                double mean = 0, total = 0;
                for (int i = 0; i < window; ++i) mean += pcm[start+i];
                mean /= window;
                for (int i = 0; i < window; ++i) {
                    double x = pcm[start+i]-mean;
                    total += x*x;
                }
                if (total < window*220.0*220) continue;
                double best = 0;
                for (int lag = minLag-1; lag <= maxLag+1; ++lag)
                {
                    double sum = 0, a = 0, b = 0;
                    for (int i = 0; i < window-lag; ++i)
                    {
                        double x = pcm[start+i]-mean, y = pcm[start+i+lag]-mean;
                        sum += x*y; a += x*x; b += y*y;
                    }
                    corr[lag] = sum / Math.Sqrt(Math.Max(1, a*b));
                    if (lag >= minLag && lag <= maxLag) best = Math.Max(best,corr[lag]);
                }
                for (int lag = minLag; lag <= maxLag; ++lag)
                {
                    if (corr[lag] < Math.Max(.60,best*.92) ||
                        corr[lag] < corr[lag-1] || corr[lag] <= corr[lag+1]) continue;
                    estimates.Add(24000.0/lag);
                    break;
                }
            }
            if (estimates.Count < 3) return "n/a";
            estimates.Sort();
            return estimates[estimates.Count/2].ToString("F0", CultureInfo.InvariantCulture);
        }

        static void Save(VoiceStyle style, byte[] bytes)
        {
            if (bytes == null || bytes.Length < 24000 || bytes.Length > 480000 || (bytes.Length & 1) != 0)
                throw new InvalidDataException();
            short[] pcm = new short[bytes.Length/2];
            Buffer.BlockCopy(bytes,0,pcm,0,bytes.Length);
            double peak = 0, sum = 0;
            int clipped = 0;
            foreach (short sample in pcm)
            {
                double value = sample/32768.0;
                peak = Math.Max(peak,Math.Abs(value));
                sum += value*value;
                if (sample == Int16.MinValue || sample == Int16.MaxValue) clipped++;
            }
            double rms = Math.Sqrt(sum/pcm.Length);
            if (peak < .005 || rms < .0005) throw new InvalidDataException();
            string pitch = Pitch(pcm);
            style.CacheSample(bytes);
            byte[] saved = style.ReadSample();
            if (saved == null || !saved.SequenceEqual(bytes)) throw new InvalidDataException();
            Report("CACHED {0} base={1} duration={2:F3}s RMS={3:F1}dBFS peak={4:F1}dBFS clipped={5} median_F0_Hz={6} verified",
                style.Id,style.Base,pcm.Length/24000.0,20*Math.Log10(rms),20*Math.Log10(peak),clipped,pitch);
        }

        static async Task<bool> CheckBase(string expected, string phase)
        {
            string current = (await CodexVoices.ReadAsync()).Selected;
            Report("{0} selected={1}",phase,current);
            if (current == expected) return true;
            Report("STOP expected={0}, shared voice differs. No more samples.",expected);
            return false;
        }

        static async Task<bool> Restore(string target)
        {
            // A failed write can have reached the server. Re-read before deciding
            // whether to restore, and never overwrite another client's new choice.
            try
            {
                string current = null;
                try { current = (await CodexVoices.ReadAsync()).Selected; }
                catch (Exception) { Report("RESTORE could not read current choice. Retrying the read."); }
                if (current == null) current = (await CodexVoices.ReadAsync()).Selected;
                if (current == target)
                {
                    Report("RESTORE {0} -> {1}",target,Original);
                    await CodexVoices.ChangeAsync(target,Original);
                }
                else if (current != Original)
                    Report("RESTORE skipped, shared voice is now {0}.",current);
            }
            catch (Exception ex) { Report("RESTORE attempt uncertain ({0}). Checking again.",Failure(ex)); }
            try
            {
                string verified = (await CodexVoices.ReadAsync()).Selected;
                Report("RESTORE selected={0} verified={1}",verified,verified == Original);
                return verified == Original;
            }
            catch (Exception ex) { Report("RESTORE verification failed ({0}).",Failure(ex)); return false; }
        }

        static async Task<int> Run(string[] args)
        {
            if (args.Length == 1 && args[0] == "--read-only")
            {
                Report("READ ONLY selected={0}",(await CodexVoices.ReadAsync()).Selected);
                return 0;
            }
            if ((args.Length != 2 && args.Length != 3) || args[0] != "--prepare" ||
                (args[1] != Original && args[1] != "himari" && args[1] != "rindo")) return 2;
            string target = args[1];
            var styles = Array.FindAll(VoiceStyle.All,
                s => s.Base == target && (args.Length == 2 || args[2] == s.Id));
            if (styles.Length == 0) { Report("No matching style. No account action attempted."); return 2; }
            if (!await CheckBase(Original,"INITIAL")) return 2;
            bool attempted = false, success = true, restored = true;
            Task<bool> restoreTask = null;
            try
            {
                if (target != Original && !stopAfterSample)
                {
                    Report("TEMPORARY {0} -> {1}",Original,target);
                    attempted = true;
                    await CodexVoices.ChangeAsync(Original,target);
                    await Task.Delay(1200);
                }
                foreach (var style in styles)
                {
                    if (stopAfterSample || !await CheckBase(target,"BEFORE "+style.Id)) { success = false; break; }
                    byte[] sample = null;
                    try
                    {
                        Report("GENERATE {0} base={1}",style.Id,target);
                        sample = await VoiceAudition.GenerateAsync(style,CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        Report("FAILED {0} generation ({1})",style.Id,Failure(ex));
                        success = false;
                    }
                    if (!await CheckBase(target,"AFTER "+style.Id)) { success = false; break; }
                    if (sample == null) { success = false; continue; }
                    try { Save(style,sample); }
                    catch (Exception ex)
                    {
                        Report("FAILED {0} cache ({1})",style.Id,Failure(ex));
                        success = false;
                    }
                }
            }
            catch (Exception ex) { Report("Preparation stopped ({0}).",Failure(ex)); success = false; }
            finally
            {
                // C# 5 does not allow await in a finally. Start restoration here,
                // and keep the dispatcher alive until completion below.
                if (attempted) restoreTask = Restore(target);
            }
            if (attempted) restored = await restoreTask;
            return !restored ? 3 : (success && !stopAfterSample ? 0 : 1);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            using (var gate = new Mutex(false,@"Local\NagiDeskPrepareVoices"))
            {
                bool owner;
                try { owner = gate.WaitOne(0); } catch (AbandonedMutexException) { owner = true; }
                if (!owner) { Report("Another preparation is active."); return 2; }
                try
                {
                    Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs e) {
                        e.Cancel = true;
                        stopAfterSample = true;
                        Report("Stop requested. Waiting for active work and restoration.");
                    };
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Startup += async delegate {
                        int code = 1;
                        try { code = await Run(args); }
                        catch (Exception ex) { Report("Preparation failed ({0}).",Failure(ex)); }
                        finally { app.Shutdown(code); }
                    };
                    return app.Run();
                }
                finally { gate.ReleaseMutex(); }
            }
        }
    }
}
