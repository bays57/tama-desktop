using System;
using System.Text;
using System.Threading;
using NagiDesk;

class LiveCheck
{
    // Explicitly invoked only. One Codex request, using a fictional example.
    static int Main(string[] args)
    {
        Console.OutputEncoding=Encoding.UTF8;
        Console.WriteLine("Desktop package found: "+CodexChat.Available);
        if(!CodexChat.Available)return 1;
        if(args.Length==1 && args[0]=="--image"){
            using(var picture=new System.Drawing.Bitmap(280,240))
            using(var g=System.Drawing.Graphics.FromImage(picture))
            using(var data=new System.IO.MemoryStream()){
                g.Clear(System.Drawing.Color.White);
                g.FillEllipse(System.Drawing.Brushes.Blue,55,30,175,175);
                picture.Save(data,System.Drawing.Imaging.ImageFormat.Png);
                var answer=CodexChat.ReplyAsync("あなたはゲーム制作の友達、星雲の子のたま。","ゲーム制作",
                    new string[0],"これ、何色の何に見える？ 一言で。","sample.png",Convert.ToBase64String(data.ToArray()),"",CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine(answer);
                return answer.Contains("青")?0:1;
            }
        }
        var reply=CodexChat.ReplyAsync("あなたは星雲の子たま。ゲームを作る友達。遊ぶ側の自分の感想を一言だけ。","ゲーム制作",
            new string[]{"坂に置いた宝箱が転がっちゃう。","僕、追いかけたい。"},"いっそ全部の宝箱をそうしてみる？",null,null,"",CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine(reply);return String.IsNullOrWhiteSpace(reply)?1:0;
    }
}
