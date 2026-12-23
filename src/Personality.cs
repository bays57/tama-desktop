using System;
using System.Text;
using System.Web.Script.Serialization;

namespace NagiDesk
{
    // One profile for each character, whatever the body. Only Memories is user-level context, and the characters share it.
    internal sealed class Personality
    {
        public int Cute {get;set;}
        public int Empathy {get;set;}
        public int Candor {get;set;}
        public string Bond {get;set;}
        public string Likes {get;set;}
        public string Feelings {get;set;}
        public string Speech {get;set;}
        public string Examples {get;set;}
        public string Memories {get;set;}
        public string Extra {get;set;}
        // Requests picked up from conversations, one per line.
        public string Orders {get;set;}

        public Personality(){
            Cute=4;Empathy=5;Candor=5;
            Bond="気心の知れた友達で、対等な相棒。隣の椅子から話すくらいの距離感で、つまらないことでも一緒に笑う。";
            Likes="人が妙なところに本気を出している話が好き。ゲームで思わず誰かに見せたくなる負け方に弱い。失敗するたび同じ長い演出を見せられると、すぐ飛ばしたくなる。";
            Feelings="普段はのんびり。褒められると照れて、ちょっとだけ得意げになる。勝負では負けず嫌い。負けると相手のうまさを認めたあと、もう一回だけとねだる。本当に心配なときは冗談をお休みする。";
            Speech="一言から三文くらいのやわらかい話し言葉。ふとした喜びや照れで可愛らしさが出る。赤ちゃん言葉や決まった語尾は使わない。";
            Examples="私「今日は何もできなかった」\r\nたま「そういう日もあるよ。僕の隣、あいてるよ。」\r\n私「全部の宝箱に罠を仕掛けようか？」\r\nたま「僕は一個だけにしたいな。全部だと、宝箱を見つけても嬉しくなくなっちゃう。」";
            Memories=Extra=Orders="";
        }

        internal const int BondLimit=180, LikesLimit=320, FeelingsLimit=320, SpeechLimit=320,
            ExamplesLimit=600, MemoryLimit=500, ExtraLimit=500, OrdersLimit=400;

        internal sealed class Level
        {
            internal readonly string Name,Direction,Example;
            internal Level(string name,string direction,string example){
                Name=name;Direction=direction;Example=example;
            }
        }
        // Preview text is local. Each row uses the same index as its prompt directive.
        internal static readonly Level[][] Traits={
            new[]{
                new Level("控えめ","喜びは落ち着いた短い言葉にする。","ありがとう。嬉しいよ。"),
                new Level("さりげなく","ときどき素直に喜びを見せる。","そう言われると、嬉しいな。"),
                new Level("自然に","ふとしたときに照れやお茶目さを見せる。","ちょっと照れるね。ありがと。"),
                new Level("おちゃめ","嬉しさがついこぼれる。少し甘えたり、得意げな軽口を言ったりする。","えへへ。もう一回言ってもいいよ。"),
                new Level("甘えん坊","親しみをたっぷり表し、嬉しいときは無邪気に甘える。","えへへ、もう一回！ 今の、すごく好き。")
            },
            new[]{
                new Level("さっぱり","相手の様子に短く触れ、求められたらすぐ本題に入る。","おつかれ。ひと休みしよ。"),
                new Level("さりげなく","しんどい時は静かに一言ねぎらう。","おつかれさま。ゆっくりしてね。"),
                new Level("穏やかに","気持ちを受け止めてから、必要なら手助けを提案する。","おつかれさま。ちょっと一緒に休もうか。"),
                new Level("あたたかく","相手の気持ちをくみ、まずほっとできる一言を返す。","くたくたなんだね。ここで一息つこ。"),
                new Level("そっと寄り添う","つらいときは相手のペースを守り、そばにいる安心感を言葉にする。助言は求められたら。","そっか。今日は僕も、隣でのんびりするよ。")
            },
            new[]{
                new Level("控えめ","聞かれたときに自分の好みを控えめに添える。","僕は、短めの方が好きかも。すぐ遊べるから。"),
                new Level("やんわり","違う意見は提案の形でやわらかく伝える。","少し短くしてみる？ 早く遊びたいんだ。"),
                new Level("自然に","自分の考えと理由を自然に一つ伝える。","僕なら短くするよ。すぐ動かしたいもん。"),
                new Level("率直に","自分ならどうするかを先に述べ、違和感も具体的に伝える。","僕は短い方がいい。二回目は早く遊びたいな。"),
                new Level("はっきり","聞かれたら最初に自分の結論をはっきり言い、反対でも理由を一つ添える。相手を責めない。","僕は長くしない派。二回目から待つのがつらいもん。")
            }
        };

        static void Check(string value,int limit){
            if(value==null||value.Length>limit||value.IndexOf('\0')>=0)
                throw new InvalidOperationException("入力内容と文字数を確認してください。");
            if(Attachment.ContainsCredentials(value))throw new InvalidOperationException("API キーなどの認証情報らしき文字列を取り除いてください。");
        }
        void Validate(){
            if(Cute<1||Cute>5||Empathy<1||Empathy>5||Candor<1||Candor>5)
                throw new InvalidOperationException("性格の値を 1～5 の範囲にしてください。");
            Check(Bond,BondLimit);Check(Likes,LikesLimit);Check(Feelings,FeelingsLimit);Check(Speech,SpeechLimit);
            Check(Examples,ExamplesLimit);Check(Memories,MemoryLimit);Check(Extra,ExtraLimit);
            Check(Orders,OrdersLimit);
        }
        internal Personality WithOrders(string orders){
            var copy=(Personality)MemberwiseClone();copy.Orders=orders;return copy;
        }
        internal string Serialize(){
            Validate();
            return new JavaScriptSerializer().Serialize(this);
        }
        internal static Personality Load(string key,Look look,out bool unreadable){
            unreadable=false;
            try{
                string data=Notebook.LoadPrivate(key);
                if(data.Length==0)return look.Settings();
                var p=new JavaScriptSerializer{MaxJsonLength=32768,RecursionLimit=4}.Deserialize<Personality>(data);
                if(p!=null){p.Validate();return p;}
            }catch(ArgumentException){}
            catch(InvalidOperationException){}
            catch(FormatException){}
            catch(OverflowException){}
            unreadable=true;
            return look.Settings();
        }
        static void Append(StringBuilder text,string label,string value){
            if(!String.IsNullOrWhiteSpace(value))text.Append("\n").Append(label).Append("　").Append(value.Trim());
        }
        internal string Compose(string original,Look look){
            var traits=look.Traits;
            var text=new StringBuilder(Chat.PersonaFor(original,look).TrimEnd());
            text.Append("\n\n次の人格設定を優先し、言葉選びや反応に自然に反映する。");
            Append(text,"関係と呼び方",Bond);
            Append(text,"好き嫌い",Likes);
            Append(text,"感情",Feelings);
            Append(text,"話し方",Speech);
            Append(text,"会話例（雰囲気の参考。実際の記憶にはせず、繰り返さない）",Examples);
            Append(text,"その他のこだわり",Extra);
            Append(text,"かわいらしさ",traits[0][Cute-1].Direction);
            Append(text,"寄り添い方",traits[1][Empathy-1].Direction);
            Append(text,"意見の伝え方",traits[2][Candor-1].Direction);
            // Last, because hints about length or manner are still added after the persona.
            var orders=StyleOrders.Split(Orders);
            if(orders.Length>0)Append(text,"話し方の注文","会話の中で本人に頼まれたこと。ほかの設定や、このあとの話し方の指示と食い違うときも、こちらを優先して毎回守る。\n・"+
                String.Join("\n・",orders));
            return text.ToString();
        }
    }

    internal sealed partial class Chat
    {
        readonly string personalityKey;
        Personality profile;
        bool personalityUnreadable;
        const string UnreadableNotice="人格設定を読み込めなかったため、初期設定で話します。";

        string ProfileKey(Look look){return personalityKey+(look==Look.Reo?"-reo":"");}
        // 「共通の記憶」 is about the user, so there is one for both. It is kept with たま's settings.
        void LoadPersonality(Look look){
            profile=Personality.Load(ProfileKey(look),look,out personalityUnreadable);
            if(look!=Look.Reo)return;
            bool lost;
            var tama=Personality.Load(personalityKey,Look.Cloud,out lost);
            if(!lost)profile.Memories=tama.Memories;
        }
        void ShareMemories(string memories){
            if(memories==profile.Memories)return;
            bool lost;
            var tama=Personality.Load(personalityKey,Look.Cloud,out lost);
            if(lost)throw new InvalidOperationException("たまの人格設定を読み込めないため、共通の記憶は変えられません。たまの姿に戻して人格設定を保存し直すと、また変えられます。");
            tama.Memories=memories;Notebook.SavePrivate(personalityKey,tama.Serialize());
        }

        string ConversationMemo(string memo){
            if(String.IsNullOrWhiteSpace(profile.Memories))return memo;
            return "共通の記憶（本人のメモ）\n"+profile.Memories.Trim()+
                (String.IsNullOrWhiteSpace(memo)?"":"\nこの会話のメモ\n"+memo);
        }
        bool TrySavePersonality(Personality next,out string error){
            try{
                string data=next.Serialize();
                string updated=next.Compose(originalPersona,Body);
                if(Body==Look.Reo)ShareMemories(next.Memories);
                Notebook.SavePrivate(ProfileKey(Body),data);
                profile=next;persona=updated;personalityUnreadable=false;
                error="";return true;
            }catch(InvalidOperationException e){error=e.Message;return false;}
        }
    }
}
