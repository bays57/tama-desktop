using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using NagiDesk;
class CheckStream {
    // Opt-in live test. Uses two fictional prompts and consumes Codex usage.
    static int Main(){
        Console.OutputEncoding=Encoding.UTF8;
        try{
            using(var app=new CodexStream()){
                foreach(string question in new[]{"坂の宝箱が転がったらどう思う？","いっそ全部の宝箱を転がそうかな？"}){
                    var sw=Stopwatch.StartNew();int first=-1;
                    string answer=app.Reply(CodexChat.Compose("あなたはゲームが好きなたま。自然な一言で返事して。","ゲーム制作",new string[0],question,null,null,""),
                        part=>{if(first<0)first=(int)sw.ElapsedMilliseconds;},CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine("First delta {0}ms; complete {1}ms. {2}",first,sw.ElapsedMilliseconds,answer);
                    if(first<0)return 1;
                }
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e.Message);return 1;}
    }
}
