using System;
using System.IO;
using System.Security;

namespace NagiDesk
{
    // Reo has his own synthetic reference and two independent engine choices.
    // A missing key uses the bundled voice when the local model is installed.
    internal static class ReoSpeech
    {
        internal const string Name="れおの少年声";
        // Qwen3-TTS VoiceDesign 1.7B, Japanese, seed 8551. The original
        // synthetic take was sped up 17% and long pauses shortened to 310 ms.
        internal const string Line="俺はれお。よし、もう一回だ。次は俺と一緒に、あの坂を飛び越えようぜ。";
        internal static readonly TamaDesign Design=new TamaDesign{Id="Reo",Name=Name};

        internal static string Key(bool direct){return direct?"reo-direct-v1":"reo-output-v1";}
        internal static bool Enabled(bool direct)
        {
            if(!CottonSettings.Available)return false;
            try{
                string choice=Notebook.LoadPrivate(Key(direct));
                return choice==""||choice=="reo";
            }
            catch(InvalidOperationException){return false;}
        }
        internal static void SetEnabled(bool direct,bool enabled)
        {
            if(enabled&&!CottonSettings.Available)throw new InvalidOperationException("音声合成エンジンの準備が必要です。");
            Notebook.SavePrivate(Key(direct),enabled?"reo":"native");
        }
        // The installed Japanese Windows voice can be used without a GPU.
        // Enclose only escaped dialogue in the prosody element.
        internal static string WindowsLine(string text)
        {
            return "<speak version=\"1.0\" xml:lang=\"ja-JP\" xmlns=\"http://www.w3.org/2001/10/synthesis\">"+
                "<prosody pitch=\"-18%\" rate=\"+16%\" volume=\"92\">"+SecurityElement.Escape(text)+"</prosody></speak>";
        }

        // Existing installations have a K-only script on disk. Start the new
        // worker from this executable so an update never replaces that copy.
        internal static byte[] WorkerSource()
        {
            using(var stream=typeof(ReoSpeech).Assembly.GetManifestResourceStream("CottonScript"))
            using(var reader=new BinaryReader(stream))
                return reader.ReadBytes(checked((int)stream.Length));
        }
    }
}
