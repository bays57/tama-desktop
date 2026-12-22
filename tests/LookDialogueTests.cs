using System;

namespace NagiDesk
{
    // Exercise both looks without starting Codex, a browser or an audio session.
    internal static class LookDialogueTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }
        static string Say(string question,bool dragon)
        {
            return Demo.Reply("雑談",null,question,null,null,dragon);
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
                string repeat=Demo.Reply("雑談",new[]{text,first},text,null,null,true);
                foreach(string cloud in new[]{"雲の羽","星のしっぽ","額の三日月","星雲の子","雲の精霊","瞳の星"})
                    Check(!first.Contains(cloud)&&!repeat.Contains(cloud),"appearance mismatch: "+text);
            }
            foreach(string text in new[]{"うなずいて","考える顔","おやすみ","こんにちは","ジャンプ","坂を転がる宝箱","ありがとう"})
                Check(Say(text,true)==Say(text,false),"shared character: "+text);
            Check(CodexSync.PromptFor(false)==CodexSync.Prompt&&CodexSync.DraftUriFor(false)==CodexSync.DraftUri,"legacy draft");
            foreach(bool dragon in new[]{false,true}){
                string prompt=CodexSync.PromptFor(dragon),uri=CodexSync.DraftUriFor(dragon);
                Check(Say("ただいま、疲れたよ",dragon).Contains("隣"),"tired greeting gets company");
                Check(Say("疲れたけど続けるか迷ってる",dragon).Contains("休む"),"offer an opinion when asked");
                Check(Say("たま、かわいいね",dragon).Contains("えへへ"),"takes a compliment");
                string idea="坂で宝箱が転がるんだけど、全部の宝箱でやったらどう？";
                string answer=Demo.Reply("ゲーム制作",null,idea,null,null,dragon);
                Check(answer.Contains("一個だけ")&&answer.Contains("坂の下"),"one-turn chest question gets a preference and a reason");
                Check(Say("たまってだれ",dragon)==Say("タマってだれ",dragon)&&Say("タマってだれ",dragon).Contains("僕はたま"),
                    "both forms of address get a hiragana introduction");
                Check(prompt.Contains("青晶の竜")==dragon&&prompt.Contains("雲の精霊")!=dragon,"prompt appearance");
                foreach(string word in new[]{"「たま」","「僕」","ゲーム作り仲間","真顔で冗談","作業は頼まれたときだけ"})
                    Check(prompt.Contains(word),"shared persona: "+word);
                Check(uri.StartsWith("codex://new?prompt=")&&uri.Length<2000&&!uri.Contains("&"),"single draft");
                Check(Uri.UnescapeDataString(uri.Substring(uri.IndexOf('=')+1))==prompt,"draft contents");
            }
            Console.WriteLine("LookDialogueTests passed.");
        }
    }
}
