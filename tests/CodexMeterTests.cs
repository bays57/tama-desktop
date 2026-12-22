using System;
using System.Diagnostics;
using System.Threading;

namespace NagiDesk
{
    internal static class CodexMeterTests
    {
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception("CodexMeter: "+label);
        }
        static void Identity()
        {
            const string family="OpenAI.Codex_2p2nqsd0c76g0";
            const string root=@"C:\Program Files\WindowsApps\OpenAI.Codex_1.2.3.4_x64__2p2nqsd0c76g0";
            string path=root+@"\app\ChatGPT.exe";
            Check(CodexMeter.Matches(family,root,path),"desktop");
            Check(CodexMeter.Matches(family,root,path.ToLowerInvariant()),"case");
            Check(CodexMeter.Matches(family,root,root+@"\app\Codex.exe"),"older desktop");
            Check(!CodexMeter.Matches(family,root,root+@"\app\resources\codex.exe"),"CLI");
            Check(!CodexMeter.Matches(family,root,path+".exe"),"suffix");
            Check(!CodexMeter.Matches(family,root,root+@"-other\app\ChatGPT.exe"),"other package path");
            Check(!CodexMeter.Matches(family,root,@"C:\Tools\ChatGPT.exe"),"same name");
            Check(!CodexMeter.Matches(family+"x",root,path),"different family");
            Check(!CodexMeter.Matches(family,"","app\\ChatGPT.exe"),"missing package");
            Check(!CodexMeter.Matches(family,"relative",@"relative\app\Codex.exe"),"relative path");
            Check(CodexMeter.Target(0)==null,"system session");
            using(var self=Process.GetCurrentProcess())
            using(var handle=CodexMeter.Target((uint)self.Id))Check(handle==null,"unpackaged process");
        }
        static void Dynamics()
        {
            var e=new CodexMeter.Envelope();
            foreach(double v in new[]{0,.009,-1,double.NaN,double.PositiveInfinity}){
                e.Update(v,0);
                Check(!e.Speaking&&e.Level==0,"quiet or invalid input");
            }
            e.Update(.12,26);
            Check(e.Speaking&&e.Level>0&&e.Level<1,"attack");
            double high=e.Level;
            e.Update(0,52);
            Check(e.Speaking&&e.Level>0&&e.Level<high,"short pause");
            e.Update(.006,130);
            e.Update(0,240);
            Check(e.Speaking,"hold during quiet speech");
            e.Update(0,300);
            Check(!e.Speaking&&e.Level==0,"silence");
            for(int i=0;i<100;i++){
                e.Update(3,330+26*i);
                Check(e.Speaking&&e.Level>0&&e.Level<=1,"clamp");
            }
        }
        // Optional read-only system probe. Never creates or plays an audio stream.
        static void Probe()
        {
            int matched=0, skipped=0;
            foreach(string name in new[]{"ChatGPT","Codex"})
                foreach(var process in Process.GetProcessesByName(name))
                    using(process)
                    using(var target=CodexMeter.Target((uint)process.Id)){
                        if(target!=null)matched++;
                        else skipped++;
                    }
            Console.WriteLine("Verified desktop processes={0}, excluded candidates={1}",matched,skipped);
            using(var meter=new CodexMeter()){
                meter.Start();
                meter.Start();
                var clock=Stopwatch.StartNew();
                while(meter.Scans<2&&clock.ElapsedMilliseconds<6000)Thread.Sleep(30);
                Console.WriteLine("Scans={0}, render devices={1}, connected={2}, status={3}",
                    meter.Scans,meter.Devices,meter.Connected,meter.Status);
                Check(meter.Scans>=2,"session refresh");
                Check(meter.Status==(meter.Connected?"Codex と連動中":
                    meter.Devices==0?"音声出力がありません":"Codex の音声待ち"),"status");
                Check(meter.Level>=0&&meter.Level<=1,"level range");
                meter.Dispose();
                Check(!meter.Connected&&!meter.Speaking&&meter.Level==0&&meter.Status=="停止中","stopped");
            }
        }
        static int Main(string[] args)
        {
            Identity();
            Dynamics();
            using(var meter=new CodexMeter()){
                Check(!meter.Connected&&!meter.Speaking&&meter.Level==0&&meter.Status=="停止中","initial state");
                meter.Dispose();
                bool rejected=false;
                try{meter.Start();}catch(ObjectDisposedException){rejected=true;}
                Check(rejected,"start after dispose");
            }
            if(Array.IndexOf(args,"--probe")>=0)Probe();
            Console.WriteLine("CodexMeterTests passed.");
            return 0;
        }
    }
}
