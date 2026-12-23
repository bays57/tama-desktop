using System;
using System.Collections.Generic;

namespace NagiDesk
{
    // A choice in 「姿の設定」. 「星雲の子」 and 「青晶の竜」 are two bodies of たま. 「れお」 is たま's opposite
    // number: the name, the lines below, the persona and its settings change together with the body.
    internal sealed class Look
    {
        internal readonly string Id,Name,Note;
        internal string Who="たま",Me="僕";
        // What the app itself says for the character: with nothing said yet in either topic, before a call,
        // after a lost reply, when a shared screen is gone, and when a call ends by itself.
        internal string Greeting,AtWork="今日はどこを一緒に遊んでみようか。",
            OnPhone="もしもし。僕が話してる途中でも、思いついたらそのまま話しかけてね。",
            Lost="ごめん、返事が途切れちゃった。もう一回話してみて。",
            Unshared="画面の共有が止まったよ。続けるなら、ゲームを選び直してね。",
            TimesUp="いったん通話を終わりにするね。続けるなら、もう一度かけてね。",
            Dropped="ごめん、通話が切れちゃった。続けるなら、もう一度かけてね。";

        internal static readonly Look
            Cloud=new Look("cloud","星雲の子","雲の姿の、たま"){Greeting="おかえり。雲の上、ひとり分あけといたよ。"},
            Dragon=new Look("dragon","青晶の竜","竜の姿の、たま"){Greeting="おかえり。しっぽ、どけとくね。ここ座る？"},
            Reo=new Look("reo","れお","強気で、忖度なし"){Who="れお",Me="俺",
                Greeting="来たか。で、今日は何の話だ？　思ったことは、そのまま言うからな。",
                AtWork="見せてみろ。つまらなかったら、つまらないって言うからな。",
                OnPhone="おう、聞こえてる。俺が話してる途中でも、割り込んでいいぞ。",
                Lost="悪い、返事が途切れた。もう一回言ってくれ。",
                Unshared="画面の共有が止まったぞ。続けるなら、ゲームを選び直してくれ。",
                TimesUp="いったん切るぞ。続けるなら、もう一度かけてくれ。",
                Dropped="悪い、通話が切れた。続けるなら、もう一度かけてくれ。"};
        internal static readonly Look[] All={Cloud,Dragon,Reo};
        Look(string id,string name,string note){Id=id;Name=name;Note=note;}
        internal static Look Find(string id){return Array.Find(All,look=>look.Id==id)??Cloud;}

        internal Personality Settings(){return this==Reo?ReoVoice.Settings():new Personality();}
        internal Personality.Level[][] Traits{get{return this==Reo?ReoVoice.Traits:Personality.Traits;}}

        // Both names, also as speech recognition may spell them. A message or a spoken command can start with one.
        internal const string Called=@"(?:(?:タマ|たま|玉|多摩|レオ|れお|玲央|怜央|礼央|(?i:tama|reo|leo))ー?)";

        // The two share one conversation, with the user on even lines. れお's replies are stored with a mark.
        // たま's have none, like all older ones.
        const string Mark="［れお］";
        internal string Sign(string reply){return this==Reo?Mark+reply:reply;}
        static bool Marked(IList<string> lines,int i){return i<lines.Count&&lines[i].StartsWith(Mark,StringComparison.Ordinal);}
        // Nobody says the heading of a suggestion.
        internal static string Speaker(IList<string> lines,int i)
        {
            if(i%2!=0)return Marked(lines,i)?Reo.Who:Cloud.Who;
            return lines[i].StartsWith(GameShot.Marker,StringComparison.Ordinal)?"":"自分";
        }
        internal static string Words(IList<string> lines,int i)
        {
            if(i%2!=0)return Marked(lines,i)?lines[i].Substring(Mark.Length):lines[i];
            return Speaker(lines,i)==""&&Marked(lines,i+1)?Reo.Heading+lines[i].Substring(GameShot.Marker.Length):lines[i];
        }
        internal string Heading{get{return GameShot.Marker.Replace(Cloud.Who,Who);}}

        // The conversation for a request. A reply by the other one says so, or its manner of speech would carry over.
        internal string[] Recall(IList<string> lines)
        {
            var known=new string[lines.Count];
            for(int i=0;i<known.Length;i++){
                string who=Speaker(lines,i);
                known[i]=(i%2==0||who==Who?"":"［"+who+"の返事］")+Words(lines,i);
            }
            return known;
        }
        // Explains that label, if the part of the conversation that is sent has one.
        internal string Company(IList<string> lines)
        {
            for(int i=Math.Max(0,lines.Count-12);i<lines.Count;i++){
                string who=Speaker(lines,i);
                if(i%2!=0&&who!=Who)return "\n過去の会話で先頭に［"+who+"の返事］とあるのは、もう一人の相棒「"+who+
                    "」が話したもの。内容は覚えておき、口調は合わせない。自分の返事にこの目印は付けない。";
            }
            return "";
        }
    }
}
