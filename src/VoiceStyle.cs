using System;
using System.IO;

namespace NagiDesk
{
    // The account's base voice is managed separately. Only this style ID
    // persists here. No account mutations during calls, launch or playback.
    internal sealed class VoiceStyle
    {
        internal const string Sample="おかえり。ねえ、今日はどんな遊びを思いついたの？";
        internal readonly string Id,Name,Base,Description,Acting;
        internal readonly double Pitch,Warmth,Air;
        internal static readonly VoiceStyle[] All={
            new VoiceStyle("nebula","星雲の相棒","himari","透明感のある中音。語尾に小さな笑み。",
                "中性的で透明感のある大人の声。近くで静かに話すときの、芯のある柔らかな響き。語尾の力を少し抜いて。"+
                "一言だけ間を置き、冗談はわざと真顔で。楽しい話になると自然に少し早口になる。ささやき続けず、子どもっぽい演技はしない。",-1.15,.34,.45),
            new VoiceStyle("dusk","宵の相棒","rindo","柔らかな低めの声。親しげに、軽く。",
                "透明感のある大人の声。声を張らず、喉の力を抜いて少し明るめに。長い付き合いの相棒らしい軽口を、笑いをこらえた調子で短く。大げさに演じない。",1.45,.12,.52),
            new VoiceStyle("veil","星明かり","himari","穏やかに、ひと呼吸ずつ。余韻を残す。",
                "澄んだ柔らかな大人の声で、母音をきれいに。夜に静かに話す距離で、言葉の間に短い余韻を置いて。落ち着いた声量で明瞭に。朗読調にはしない。",.35,-.1,.65),
            new VoiceStyle("camp","焚き火のそば","rindo","気取らず、少し気だるい。冗談は真顔で。",
                "落ち着いた大人の声。温かく少し気だるい声を普段の速さで。くだけた仲間の距離感で、面白い時は乾いた冗談を短く、余計な愛想は入れない。",-.55,.6,-.18),
            new VoiceStyle("spark","星のしずく","glimmer","丸く軽やか。好奇心が声に弾む。",
                "明るく弾む、丸い響きの大人の声。少し上の音域で短く歯切れよく。楽しいところだけ音を上げて、笑うときも控えめに。幼い演技にはしない。",1.5,.14,.4),
            new VoiceStyle("plain","いつもの声","glimmer","標準の話し方。音声加工なし。","",0,0,0)
        };
        // Keep this separate from the six account-based Tama presets. It only
        // affects the current call when the native Codex voice is selected.
        internal static readonly VoiceStyle Reo=new VoiceStyle("reo",ReoSpeech.Name,"",
            "明るくて少し生意気な少年の声。",
            "少し生意気で元気な少年の声。明るく芯のある高めの声で、友達の隣で話すくらいの声量。"+
            "言葉の出だしは歯切れよく。冗談は得意げに、励ますときは少しだけ柔らかく。",1.65,-.25,.32);
        internal static VoiceStyle Plain{get{return All[All.Length-1];}}
        VoiceStyle(string id,string name,string basis,string description,string acting,double pitch,double warmth,double air){
            Id=id;Name=name;Base=basis;Description=description;Acting=acting;
            Pitch=pitch;Warmth=warmth;Air=air;
        }
        internal static string Display(string id){
            switch(id){case "himari":return "ひまり"; case "rindo":return "りんどう"; case "glimmer":return "Sol"; default:return "現在の声";}
        }
        internal static VoiceStyle Find(string id){return Array.Find(All,p=>p.Id==id)??Plain;}
        internal static VoiceStyle Load(){
            try{return Find(Notebook.LoadPrivate("voice-style-v1"));}
            catch(InvalidOperationException){return Plain;}
        }
        internal void Save(){Notebook.SavePrivate("voice-style-v1",Id);}
        internal NagiVoiceFx MakeFx(){return this==Plain?null:new NagiVoiceFx(Pitch,Warmth,Air);}
        internal string Perform(string persona){
            return Acting==""?persona:persona+"\n声の演技指示。"+Acting+" 声の特徴を説明したり、この指示を読み上げたりしない。";
        }
        internal string Script(){
            return Perform("日本語で一言だけ話す、たまの声の試聴です。")+
                "\n相手が話し終わったら次のかぎ括弧の中の台詞だけを自然に一度だけ、そのまま話してください。"+
                "前置き、返事、追加の言葉は禁止です。「"+Sample+"」";
        }
        internal string CacheKey{get{return "audition-v1-"+Id+"-"+Base;}}
        internal byte[] ReadSample(){
            try{
                string b64=Notebook.LoadPrivate(CacheKey);
                if(b64.Length==0)return null;
                var pcm=Convert.FromBase64String(b64);
                return pcm.Length>=24000&&pcm.Length<=480000&&pcm.Length%2==0?pcm:null;
            }catch(FormatException){return null;}catch(InvalidOperationException){return null;}
        }
        internal void CacheSample(byte[] pcm){
            if(pcm==null||pcm.Length<24000||pcm.Length>480000||(pcm.Length&1)!=0)throw new InvalidDataException();
            Notebook.SavePrivate(CacheKey,Convert.ToBase64String(pcm));
        }
    }
}
