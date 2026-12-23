using System;

namespace NagiDesk
{
    // Exercise every look without starting Codex, a browser or an audio session.
    internal static class LookDialogueTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }
        static string Say(string question,bool dragon)
        {
            return Demo.Reply("雑談",null,question,null,null,dragon?Look.Dragon:Look.Cloud);
        }
        static void Main()
        {
            Check(Say("自己紹介",false)==Demo.Reply("雑談",null,"自己紹介",null,null),"legacy demo");
            Check(Say("自己紹介",false).Contains("星雲の子")&&Say("たまってだれ",false).Contains("僕はたま"),"cloud name");
            Check(Say("翼",false).Contains("雲")&&Say("しっぽ",false).Contains("星"),"cloud traits");
            string name=Say("自己紹介",true);
            Check(name.Contains("たま")&&name.Contains("青晶の竜"),"same Tama");
            Check(Say("どんな見た目？",true).Contains("青緑の鱗"),"scales");
            Check(Say("目の色は？",true).Contains("金色")&&Say("角は？",true).Contains("金色"),"eyes and horns");
            Check(Say("翼",true).Contains("紫水晶"),"wings");
            Check(Say("首飾り",true).Contains("しずく形の水晶"),"pendant");
            foreach(string text in new[]{"飛んで","回って","おはよう","しっぽ","三日月","瞳","翼","前足","マシュマロ","雲","星座"}){
                string first=Say(text,true);
                string repeat=Demo.Reply("雑談",new[]{text,first},text,null,null,Look.Dragon);
                foreach(string cloud in new[]{"雲の羽","星のしっぽ","額の三日月","星雲の子","雲の精霊","瞳の星"})
                    Check(!first.Contains(cloud)&&!repeat.Contains(cloud),"appearance mismatch: "+text);
            }
            foreach(string text in new[]{"うなずいて","考える顔","おやすみ","こんにちは","ジャンプ","坂を転がる宝箱","ありがとう"})
                Check(Say(text,true)==Say(text,false),"shared character: "+text);
            Check(CodexSync.PromptFor(Look.Cloud)==CodexSync.Prompt&&CodexSync.DraftUriFor(Look.Cloud)==CodexSync.DraftUri,"legacy draft");
            foreach(bool dragon in new[]{false,true}){
                var look=dragon?Look.Dragon:Look.Cloud;
                string prompt=CodexSync.PromptFor(look),uri=CodexSync.DraftUriFor(look);
                Check(Say("ただいま、疲れたよ",dragon).Contains("隣"),"tired greeting gets company");
                Check(Say("疲れたけど続けるか迷ってる",dragon).Contains("休む"),"offer an opinion when asked");
                Check(Say("たま、かわいいね",dragon).Contains("えへへ"),"takes a compliment");
                string idea="坂で宝箱が転がるんだけど、全部の宝箱でやったらどう？";
                string answer=Demo.Reply("ゲーム制作",null,idea,null,null,look);
                Check(answer.Contains("一個だけ")&&answer.Contains("坂の下"),"one-turn chest question gets a preference and a reason");
                Check(Say("たまってだれ",dragon)==Say("タマってだれ",dragon)&&Say("タマってだれ",dragon).Contains("僕はたま"),
                    "both forms of address get a hiragana introduction");
                Check(prompt.Contains("青晶の竜")==dragon&&prompt.Contains("雲の精霊")!=dragon,"prompt appearance");
                foreach(string word in new[]{"「たま」","「僕」","ゲーム作り仲間","真顔で冗談","作業は頼まれたときだけ"})
                    Check(prompt.Contains(word),"shared persona: "+word);
                Check(uri.StartsWith("codex://new?prompt=")&&uri.Length<2000&&!uri.Contains("&"),"single draft");
                Check(Uri.UnescapeDataString(uri.Substring(uri.IndexOf('=')+1))==prompt,"draft contents");
            }
            Reo();
            Console.WriteLine("LookDialogueTests passed.");
        }

        // The same cues, answered by someone else.
        static void Reo()
        {
            Func<string,string> say=text=>Demo.Reply("雑談",null,text,null,null,Look.Reo);
            Check(say("自己紹介").Contains("俺はれお")&&say("レオってだれ")==say("れおって誰")&&say("たまってだれ").Contains("たま"),"introduction");
            foreach(string text in new[]{"たまのことどう思ってる？","たまは元気？","タマと仲いい？"})Check(say(text)==say("たまってだれ"),"about Tama: "+text);
            foreach(string text in new[]{"たまに外で食べたい","たまごを割った","あたまを使う","水がたまった"})Check(!say(text).Contains("たま"),"only the name: "+text);
            Check(say("どんな見た目？").Contains("太陽宇宙")&&say("額の太陽").Contains("宝石")&&say("瞳").Contains("琥珀色")&&say("瞳").Contains("星")&&
                say("牙").Contains("一本")&&say("ほっぺ").Contains("マシュマロ")&&say("前足").Contains("四本"),"own features");
            Check(say("前髪").Contains("炎")&&say("耳飾りは？").Contains("何もつけてない")&&say("体の色").Contains("夕焼け")&&
                say("背中").Contains("深い青の星空")&&say("しっぽ").Contains("赤と金")&&say("しっぽ").Contains("太陽フレア"),"sun and space");
            Check(say("胸を張って").Contains("宇宙一")&&say("ヒーロー飛びして").Contains("ヒーロー")&&
                say("腕組みして").Contains("腕")&&say("小さな雄叫び").StartsWith("がお"),"Reo's four poses");
            Check(say("かわいいね").Contains("かっこいい")&&say("かっこいい").Contains("宇宙一"),"takes pride in looking cool");
            Check(say("坂で宝箱が転がるんだけど、全部の宝箱でやったらどう？").Contains("反対")&&say("この演出、長い？").Contains("飛ばせる"),"says no, and what to do instead");
            Check(say("疲れたけど続けるか迷ってる").StartsWith("休め")&&!say("つらい").Contains("だめ"),"takes sides on a bad day");
            Check(Demo.Reply("ゲーム制作",null,"見て","run.log","ok\nError 1\nok",Look.Reo).Contains("3行。2行目")&&
                Demo.Reply("ゲーム制作",null,"見て","empty.log","",Look.Reo).Contains("空だ"),"reads a log");
            foreach(string text in new[]{"待って","違う、そうじゃない","セーブしよう","全部の宝箱を転がす","坂で宝箱が転がる","失敗ばかりだ","疲れたけど続けるか迷ってる","今日は疲れた",
                "おやつどうぞ","手を振って","のびをして","ぴょんと跳ねて","うなずいて","嬉しい顔をして","考える顔をして","おやすみ","飛んで","一回転して","自己紹介","たまってだれ","何色？",
                "胸を張って","ヒーロー飛びして","腕組みして","小さな雄叫び","前髪","耳飾りは？","太陽フレアみたいなしっぽ",
                "おはよう","額の太陽","背中","しっぽ","牙","瞳","耳","鼻","ほっぺ","前足","かわいいね","かっこいい","ただいま","こんにちは","正直どう思う？","ありがとう","何ができる？","ジャンプ","バグが出た",
                "演出","雑談しよう","ゲームのアイデア","あれこれ"})
            foreach(string topic in new[]{"雑談","ゲーム制作"}){
                string first=Demo.Reply(topic,null,text,null,null,Look.Reo);
                string second=Demo.Reply(topic,new[]{text,first},text,null,null,Look.Reo);
                Check(first!=second&&first!=Demo.Reply(topic,null,text,null,null,Look.Cloud),"own words, not always the same: "+text);
                foreach(string word in new[]{"僕","えへへ","ごめん","くれるの？","雲","翼","羽","耳飾り","惑星","金の輪"})
                    Check(!first.Contains(word)&&!second.Contains(word),"たま's manner: "+text);
            }
            string prompt=CodexSync.PromptFor(Look.Reo),uri=CodexSync.DraftUriFor(Look.Reo);
            foreach(string word in new[]{"「れお」","「俺」","太陽宇宙","炎の前髪","青い星空","赤と金","宇宙一かっこいい","ゲーム作り仲間","忖度","人はけなさない","作業は頼まれたときだけ"})
                Check(prompt.Contains(word),"persona for Codex: "+word);
            Check(!prompt.Contains("僕")&&!prompt.Contains("たま"),"only Reo");
            Check(uri.StartsWith("codex://new?prompt=")&&uri.Length<2000&&!uri.Contains("&")&&
                Uri.UnescapeDataString(uri.Substring(uri.IndexOf('=')+1))==prompt,"single draft");
        }
    }
}
