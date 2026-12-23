using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using NagiDesk;
class CheckStream {
    // Opt-in live test. Four short fictional requests, one with a drawn picture. Consumes Codex usage.
    static string Ask(CodexStream app,string question,Attachment picture,bool interrupt=false){
        var time=Stopwatch.StartNew();int first=-1;
        using(var stop=new CancellationTokenSource()){
            string prompt=CodexChat.Compose("あなたはゲームが好きなたま。自然な一言で返事して。","ゲーム制作",new string[0],question,
                picture==null?null:picture.Name,null,"");
            try{
                string answer=app.Reply(prompt,picture,delegate{
                    if(first<0){first=(int)time.ElapsedMilliseconds;if(interrupt)stop.Cancel();}
                },stop.Token).GetAwaiter().GetResult();
                Console.WriteLine("First delta {0}ms; complete {1}ms. {2}",first,time.ElapsedMilliseconds,answer);
                return answer;
            }catch(OperationCanceledException){
                Console.WriteLine("First delta {0}ms; interrupted at {1}ms.",first,time.ElapsedMilliseconds);return "";
            }
        }
    }
    static Attachment Ball(){
        using(var picture=new Bitmap(1280,720))
        using(var g=Graphics.FromImage(picture))
        using(var data=new MemoryStream()){
            g.Clear(Color.White);g.FillEllipse(Brushes.Blue,440,160,400,400);
            picture.Save(data,ImageFormat.Jpeg);
            return new Attachment{Name="gameplay.jpg",Data=Convert.ToBase64String(data.ToArray())};
        }
    }
    static int Main(){
        Console.OutputEncoding=Encoding.UTF8;
        try{
            using(var app=new CodexStream()){
                Ask(app,"坂の宝箱が転がったらどう思う？",null);
                Ask(app,"いっそ全部の宝箱を転がそうかな？",null,true);
                Ask(app,"でも一個だけは残したいかも。",null);
                return Ask(app,"これ、何色の何に見える？ 一言で。",Ball()).Contains("青")?0:1;
            }
        }catch(Exception e){Console.WriteLine(e.Message);return 1;}
    }
}
