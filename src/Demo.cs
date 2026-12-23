using System;
using System.IO;
using System.Text.RegularExpressions;

namespace NagiDesk
{
    internal static class Demo
    {
        internal static bool Has(string text, params string[] words)
        {
            foreach (string word in words)
                if (text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // Prefer a line the user has not seen, then the least recently used one.
        internal static string Pick(string[] history, params string[] lines)
        {
            int oldest = history.Length;
            string choice = lines[0];
            foreach (string line in lines)
            {
                int i = history.Length - 1;
                while (i >= 1 && history[i] != line) i -= 2;
                if (i < 1) return line;
                if (i < oldest) { oldest = i; choice = line; }
            }
            return choice;
        }

        private static readonly Regex ErrorHint = new Regex(
            @"エラー|例外|失敗|\b(?:error\d*|fatal|failed|traceback|\w*exception)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // The number of lines, and the first one that mentions an error, or zero.
        internal static void Scan(string text, out int count, out int first)
        {
            count = first = 0;
            using (StringReader input = new StringReader(text ?? ""))
            {
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    count++;
                    if (first == 0 && ErrorHint.IsMatch(line)) first = count;
                }
            }
        }

        private static string Inspect(string[] history, string name, string text)
        {
            string label = String.IsNullOrWhiteSpace(name) ? "添付" : "「" + name + "」";
            int count, first;
            Scan(text, out count, out first);
            if (count == 0) return label + "のテキストは空みたい。";
            string size = label + "は" + count + "行だよ。";
            if (first > 0) return Pick(history,
                size + first + "行目にエラーっぽい言葉があるよ。",
                size + "エラー関連の単語が最初に出てくるのは" + first + "行目。");
            return Pick(history, size + "エラー関連の単語は見当たらなかったよ。",
                size + "デモでできるのは行数とエラー関連の単語のチェックまでだよ。");
        }

        private static string DragonReply(string[] history, string m)
        {
            if (Has(m, "飛んで", "とんで"))
                return Pick(history, "この翼、広げると案外大きいんだ。机の上、ちょっと借りるね。", "じゃあ、低空飛行で。");
            if (Has(m, "一回転", "1回転", "１回転", "くるっと回って", "回ってみて") || m == "回って")
                return Pick(history, "しっぽの先まで、きれいに一周。", "角が引っかからないように、そっとね。");
            if (Has(m, "名前", "自己紹介", "誰？", "たまって誰", "たまってだれ", "タマって誰", "タマってだれ"))
                return Pick(history, "僕はたま。今は「青晶の竜」の姿だよ。", "たまだよ。姿が変わっても、一緒に遊ぶのは相変わらず好き。");
            if (Has(m, "どんな精霊", "何の精霊", "どんな生き物", "どんな姿", "どんな見た目", "どんな竜", "どんな龍", "どんなドラゴン"))
                return Pick(history, "今は「青晶の竜」。青緑の鱗に、金色の瞳と角。翼は紫水晶の色だよ。",
                    "「青晶の竜」だよ。胸元のしずく形の水晶、光が当たるときれいなんだ。");
            if (Has(m, "おはよ")) return Pick(history, "おはよう。朝日が首飾りに当たって、ちょっとまぶしい。", "おはよ。朝ごはん、もう食べた？");
            if (Has(m, "首飾", "ネックレス", "ペンダント", "胸元", "しずく", "雫", "宝石", "結晶") ||
                (Has(m, "水晶") && !Has(m, "紫水晶", "翼", "羽")))
                return Pick(history, "首飾りのこと？　金の細工に、しずく形の水晶がひとつ。", "胸の水晶、うなずくたびに揺れるんだ。つい目で追っちゃう。");
            if (Has(m, "しっぽ", "シッポ", "尻尾"))
                return Pick(history, "しっぽの先に金の飾りがあるでしょ。しおり代わりにすると、本が閉じないんだ。", "長いから、座るときは足の前にくるっと巻いてるよ。");
            if (Has(m, "三日月", "額の月", "おでこ", "ひたい", "角は", "角が", "角って", "角の色", "の角", "ツノ", "つのは") || m == "額" || m == "角")
                return Pick(history, "この金色の角、先がすっと後ろに反ってるんだ。", "角の模様、よく見ると細かいよ。僕も鏡でじっくり見た。");
            if (Has(m, "瞳", "目の色", "目の中", "目に星", "目がキラ", "目がきら", "目が星", "目は何色", "おめめ") || m == "目")
                return Pick(history, "瞳は金色だよ。真ん中がすっと縦に細いんだ。", "金色の目って、眠いときまで目が冴えて見えるんだよね。");
            if (Has(m, "羽", "つばさ", "翼", "紫水晶", "アメジスト"))
                return Pick(history, "翼の内側、紫水晶みたいな色でしょ。細い金の筋が入ってるんだ。", "この紫の翼、たたむときはしっぽを挟まないようにしてる。");
            if (Has(m, "前足", "前あし", "前脚", "おてて", "肉球", "爪"))
                return Pick(history, "前足の爪、けっこう立派でしょ。キーボードを打つと、いい音がしそう。", "この爪で小さなボタンを一個だけ押すの、ちょっと緊張するな。");
            if (Has(m, "鱗", "うろこ", "ウロコ", "体の色", "何色"))
                return Pick(history, "鱗は青緑。光の向きで、青く見えたり緑に見えたりするよ。", "青緑の鱗のうち、胸のところだけは真珠みたいな白だよ。");
            if (Has(m, "かわいい", "可愛い", "カワイイ", "かっこいい", "格好いい"))
                return Pick(history, "えへへ。凛々しい顔のまま喜ぶの、むずかしいな。", "もう一度言ってもいいよ。聞こえてたけど。");
            if (Has(m, "星雲の子", "青晶の竜", "竜なの", "龍なの", "ドラゴンなの", "姿が変わ", "姿変わ"))
                return Pick(history, "うん、今は「青晶の竜」。こう見えても、いつものたまだよ。", "角が生えても僕は僕。負けず嫌いもそのままだよ。");
            return null;
        }

        private static string CharacterReply(string[] history, string m, bool dragon)
        {
            if (Has(m, "うなずいて", "頷いて", "うなづいて"))
                return Pick(history, "うん。聞いてるよ。", "うん、うん。");
            if (Has(m, "嬉しい顔", "うれしい顔", "嬉しそうな顔", "うれしそうな顔", "笑顔", "笑って"))
                return Pick(history, "ふふ。こんな感じ？", "もう顔に出てたかも。");
            if (Has(m, "考える顔", "考え中の顔", "考えてる顔", "考え込んで"))
                return Pick(history, "んー……なるほど。", "何を考えるか、考えてる。");
            if (Has(m, "おやすみ", "眠い", "ねむい"))
                return Pick(history, "おやすみ。ゆっくり休んでね。", "続きはまた明日。おやすみ。");
            string look = dragon ? DragonReply(history, m) : CloudReply(history, m);
            if (look != null) return look;
            if (Has(m, "ただいま")) return Pick(history, "おかえり。まずはひと息つこう。", "おかえり。隣、空いてるよ。");
            if (Has(m, "こんばんは", "こんにちは", "やっほ", "やあ")) return Pick(history, "やあ。今日はどんな感じ？", "やあ。のんびり話そう。");
            return null;
        }

        private static string CloudReply(string[] history, string m)
        {
            switch(Chat.Gesture(m)){
                case "snack":return Pick(history,
                    "わ、星のクッキー。ありがとう。とんがったとこから、いただきます。",
                    "さくっ。……あれ、ほっぺに星のかけら、ついてる？",
                    "しっぽ、揺れてる？　おいしいと、勝手に動くんだ。");
                case "wave":return Pick(history,"やっほ。こっち、見えてる？","はい、肉球まで見せとくね。");
                case "stretch":return Pick(history,"んーっ……。君もちょっと、肩回しとく？","あ。羽まで伸びた。");
                case "bounce":return Pick(history,"せーの。……着地、静かでしょ。","もう一回？　今の、けっこう高かったよ。");
            }
            if (Has(m, "飛んで", "とんで"))
                return Pick(history, "雲の羽を広げて、ふわっとね。", "じゃあ、少しだけ。");
            if (Has(m, "一回転", "1回転", "１回転", "くるっと回って", "回ってみて") || m == "回って")
                return Pick(history, "星のしっぽで、くるりとひと筆。", "一周だけね。");
            if (Has(m, "名前", "自己紹介", "誰？", "たまって誰", "たまってだれ", "タマって誰", "タマってだれ"))
                return Pick(history, "僕はたま。「星雲の子」って呼ばれる雲の精霊だよ。",
                    "たまだよ。のんびり話すのも、一緒にゲームを作るのも好き。");
            if (Has(m, "どんな精霊", "何の精霊", "どんな生き物", "どんな姿", "どんな見た目"))
                return Pick(history, "額に三日月、瞳の中には小さな星。雲の羽と星のしっぽが目印だよ。",
                    "「星雲の子」って呼ばれてるよ。前足は小さいけど、ほっぺはなかなか立派なんだ。");
            if (Has(m, "おはよ")) return Pick(history, "おはよう。僕の瞳には、まだ星が残ってるよ。", "おはよ。朝ごはん、もう食べた？");
            if (Has(m, "何味", "なに味", "なにあじ", "どんな味", "の味は") || m == "味" || m.StartsWith("味は"))
                return Pick(history, "たぶん、ほんのりバニラ。", "夕焼けの雲なら、杏の味がしそう。");
            if (Has(m, "しっぽ", "シッポ", "尻尾"))
                return Pick(history, "星のしっぽ、気づいた？　こっそり喜んでも、あの星が揺れてばれるんだ。", "しっぽの星で丸を描くのが好きなんだ。");
            if (Has(m, "三日月", "額の月", "おでこ", "ひたい") || m == "額")
                return Pick(history, "額の三日月は、満月の夜もこの形なんだ。", "僕の額の三日月、自分じゃ鏡がないと見えないのが惜しいね。");
            if (Has(m, "瞳", "目の中", "目に星", "目の星", "目がキラ", "目がきら", "目が星", "おめめ") || m == "目")
                return Pick(history, "瞳の中に小さな星があるよ。まばたきすると、一瞬だけ夜空が暗くなるんだ。", "昼間でも、僕の目の中なら星が見えるよ。");
            if (Has(m, "羽", "つばさ", "翼"))
                return Pick(history, "僕の羽は雲でできてるよ。たたむと、ちょうどいい枕になるんだ。", "雲の羽だから、風が吹くと先っぽだけふわっとほどけるよ。");
            if (Has(m, "前足", "前あし", "前脚", "おてて", "肉球"))
                return Pick(history, "小さな前足でしょ。両方そろえて、やっとほっぺが片方隠れるくらい。", "前足をそろえると、雲にすっぽり埋まるんだ。");
            if (Has(m, "ほっぺ", "頬", "赤らん", "チーク", "マシュマロ", "ましゅまろ", "もちもち", "モチモチ"))
                return Pick(history, "ほっぺは、ほんのり桃色のマシュマロみたいなんだ。", "照れるとほっぺが少し赤くなるんだ。今もちょっと。");
            if (Has(m, "かわいい", "可愛い", "カワイイ")) return Pick(history,
                "えへへ、ありがと。……しっぽ、ちょっと落ち着いて。", "もう一度言ってもいいよ。聞こえてたけど。");
            if (Has(m, "子犬", "わんこ", "わんわん")) return Pick(history, "子犬に似てるかな。おやつの話には、確かに弱いよ。", "ふふ。しっぽを振るところ、ちょっと似てるかも。");
            if (Has(m, "星座", "星空", "夜空") || m == "星") return Pick(history, "瞳の星と、しっぽの星。つないだら何座に見えるかな。", "星を三つつないだら、三角のサンドイッチに見えてきた。");
            if (Has(m, "雲", "ふわふわ", "フワフワ")) return Pick(history, "雲の羽と星のしっぽで、「星雲の子」って呼ばれてるんだ。", "ふわふわの雲にまぎれても、しっぽの星で見つかりそうだね。");
            return null;
        }

        public static string Reply(string mode, string[] history, string message, string fileName, string attachment)
        {
            return Reply(mode, history, message, fileName, attachment, Look.Cloud);
        }

        public static string Reply(string mode, string[] history, string message, string fileName, string attachment, Look look)
        {
            history = history ?? new string[0];
            string m = (message ?? "").Trim();
            if (look == Look.Reo) return ReoVoice.Demonstrate(mode, history, m, fileName, attachment);
            bool game = mode == "ゲーム制作";
            if (!String.IsNullOrEmpty(fileName) || !String.IsNullOrEmpty(attachment))
                return Inspect(history, fileName, attachment);
            if (Has(m, "待って", "静かに", "黙って")) return Pick(history, "うん。", "了解。");
            if (m.StartsWith("違う")) return Pick(history, "あ、ごめん。続き、聞かせて。", "うん、聞くよ。");

            string recent = "";
            for (int i = Math.Max(0, history.Length - 4); i < history.Length; i += 2)
                recent += (history[i] ?? "") + "\n";
            bool rolling = Has(recent, "宝箱") && Has(recent, "坂", "転が");
            if (Has(m, "セーブし", "セーブお願い", "今日はここまで") || m == "セーブ")
            {
                if (rolling && Has(m + recent, "保留") && Has(m + recent, "明日"))
                    return "明日は同じ坂で、転がる宝箱の数だけ変えて遊び比べる。\n笑えるのが何個目までか確かめよう。採用は保留。";
                if (rolling) return "メモ案だよ。\n坂を転がる宝箱。次は追いかけたくなるか試してみる。";
                return Pick(history, "おつかれさま。会話を残すなら、右上の「設定」から保存できるよ。",
                    "今日はここまでだね。右上の「設定」で会話をテキストに残せるよ。");
            }
            if (Has(m, "牛乳") && Has(m, "アイス")) return Pick(history,
                "牛乳、だいぶ冷やして持って帰ってきたね。", "で、何味にしたの？");
            bool rollingNow = Has(m, "宝箱") && Has(m, "坂", "転が");
            if ((rolling || rollingNow) && Has(m, "全部", "全て", "ぜんぶ")) return Pick(history,
                "僕は一個だけ派。最初は笑って追いかけるけど、三個目にはもう坂の下で待ってると思う。",
                "全部は反対だなあ。普通の宝箱に一個だけ混ざってるから、逃げたときにびっくりするんだもん。");
            if (rollingNow) return Pick(history,
                "えっ、僕それ一回追いかけたい。坂の途中で「これもう追いつかないな」って気づく瞬間、たぶん笑っちゃう。",
                "先回りして体で止めたい。僕ごと転がっていったら最高だな。");
            if (Has(m, "失敗ばかり", "失敗ばっか", "何やってもうまくいかない", "何をやってもうまくいかない"))
                return Pick(history, "それは悔しいね。僕、そういう日は「次こそ」ってむきになって、同じとこでまた転ぶんだ。",
                    "うん、そういう日はへこむよね。反省会は明日にして、今は僕とひと息つこ。");
            bool tired = Has(m, "疲れ", "つかれ", "しんど", "へとへと", "ヘトヘト", "くたくた");
            if (tired && Has(m, "頑張るか", "がんばるか", "続けるか", "休むか", "休もうか", "どうしよう"))
                return Pick(history, "僕は休むほうに一票。ちょっと離れて、それでも続きをやりたかったら戻ってこよ。",
                    "いったん休憩にしよ。僕もちょっと羽を休めたいし。");
            if ((tired || Has(m, "つらい", "辛い日", "愚痴")) && !Has(m, "おやすみ"))
                return Pick(history, "おつかれさま。僕、隣でちっちゃく丸まってるね。一緒にぼーっとしよ。",
                    "うん。今日は聞く係にするね。まとまってなくてもいいよ。", "そっか。話す元気が出るまで、ここにいるよ。");
            string character = CharacterReply(history, m, look == Look.Dragon);
            if (character != null) return character;
            if (Has(m, "魔法", "まほう")) return Pick(history, "今ほしいのは、布団のぬくもりをポケットにしまえる魔法。", "星をひとつ、天井に浮かべてみたいな。寝る前に眺める用。");
            if (Has(m, "ありがとう", "ありがと")) return Pick(history, "どういたしまして。", "へへ、いつでも。");
            if (Has(m, "何ができ", "なにができ", "デモ")) return Pick(history,
                "今はデモだよ。「うなずいて」や「一回転」みたいな、決まった言葉に反応するよ。",
                "決まった言葉での短いおしゃべりと、添付テキストの行数やエラーっぽい単語のチェックができるよ。");
            if (Has(m, "ジャンプ")) return Pick(history,
                "僕、崖から一歩出た瞬間に跳ぶ派。足が離れてもほんの一瞬だけジャンプを受け付けてみない？",
                "同じ段差で、ボタンを離したらすぐ落ちる版も試したいな。小さく跳んでぎりぎり着地したい。");
            if (Has(m, "バグ", "エラー", "不具合")) return Pick(history,
                "うわ、出たか。最後にうまくいったときと、何か一つ違うところある？",
                "ログがあれば、エラーっぽい言葉が最初に出る行を探せるよ。");
            if (Has(m, "演出", "ムービー") && Has(m, "毎回", "失敗するたび", "負けるたび", "リトライ"))
                return Pick(history, "僕は二回目から飛ばせるほうが好き。負けた直後って、今のところをもう一回やりたくて、指がうずうずするんだ。",
                    "僕ならリトライを押したらすぐ遊びたいな。演出の途中でも押せるようにしてみない？");
            if (Has(m, "雑談", "なにか話", "何か話", "なんか話", "暇", "ひま")) return Pick(history,
                "コンビニのアイスって、選んでるうちに手が冷えてくるよね。僕は最後までモナカと迷う。",
                "僕、雨の日のゲームでわざわざ屋根の下に入るんだよね。雨音が変わるとちょっと嬉しい。",
                "雲って、上から見てもソフトクリームに見えるのかな。いつかあそこまで飛んでみたい。");
            if (Has(m, "アイデア", "ネタ", "ゲーム", "案出して")) return Pick(history,
                "ゴールが逃げる徒競走、どう？　僕ならまず逆走して、こっちに来るか試す。",
                "落とし穴の底に表彰台を置きたい。最初に落ちた人が一位。",
                "扉の鍵がやたら重くて、持つと床が抜けるのはどう？　僕は上から鍵だけ落としてみたい。");
            if (game) return Pick(history,
                "僕ならまず、想定と逆のことをしてみたくなるな。", "どの瞬間をもう一回遊びたい？",
                "一か所だけ変えるなら、どこをいじろうか。", "うん、もうちょい聞きたい。",
                "僕は失敗した直後に、すぐやり直せると嬉しいな。");
            return Pick(history, "うんうん。それで？", "へえ、もうちょい聞かせて。", "そっか。僕、ここで聞いてるよ。",
                "うん。今はのんびり話そ。", "ふむふむ。", "今日いちばん印象に残ったのはどのへん？");
        }
    }
}
