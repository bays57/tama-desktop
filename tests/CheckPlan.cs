using System;
using System.Text;
using System.Threading;
namespace NagiDesk
{
    // Optional. No profile, conversations, notes, screenshots or API keys are used.
    // Passing --live sends a fixed synthetic question and consumes Claude plan usage.
    internal static class CheckPlan
    {
        static int Main(string[] args)
        {
            Console.OutputEncoding=Encoding.UTF8;
            try{
                if(args.Length!=1||args[0]!="--live"){
                    ClaudePlan.RequirePlan(System.IO.Path.GetTempPath(),CancellationToken.None);
                    Console.WriteLine("PASS: official Claude Code subscription sign-in detected.");
                    return 0;
                }
                var spoken=new StringBuilder();
                var result=ClaudePlan.ReplyAsync("接続テストです。半角の英字で TamaReady とだけ返してください。",null,
                    CancellationToken.None,s=>spoken.Append(s)).GetAwaiter().GetResult();
                if(result.Trim()!="TamaReady"||spoken.ToString().Trim()!="TamaReady")throw new InvalidOperationException("Unexpected text or stream.");
                Console.WriteLine("PASS: Opus 5.6 subscription text and delta.");
                return 0;
            }catch(InvalidOperationException e){Console.Error.WriteLine(e.Message);return 1;}
        }
    }
}
