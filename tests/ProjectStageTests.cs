using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NagiDesk
{
    internal static class ProjectStageTests
    {
        static readonly CancellationToken None=CancellationToken.None;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern bool CreateHardLink(string name,string source,IntPtr security);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string path,uint access,FileShare share,IntPtr security,uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool DeviceIoControl(SafeFileHandle device,uint code,byte[] input,int size,IntPtr output,
            int capacity,out int written,IntPtr overlapped);
        // An NTFS junction between two directories in the fixture. Unlike
        // symbolic links, this test works without administrator privileges.
        static void Junction(string link,string target)
        {
            Directory.CreateDirectory(link);
            using(var handle=CreateFile(link,0x40000000,FileShare.ReadWrite,IntPtr.Zero,3,0x02200000,IntPtr.Zero))
            using(var data=new MemoryStream())
            using(var writer=new BinaryWriter(data)){
                var actual=Encoding.Unicode.GetBytes(@"\??\"+target);
                var shown=Encoding.Unicode.GetBytes(target);
                writer.Write(0xa0000003u);writer.Write((ushort)(12+actual.Length+shown.Length));writer.Write((ushort)0);
                writer.Write((ushort)0);writer.Write((ushort)actual.Length);
                writer.Write((ushort)(actual.Length+2));writer.Write((ushort)shown.Length);
                writer.Write(actual);writer.Write((ushort)0);writer.Write(shown);writer.Write((ushort)0);
                int n;
                Check(!handle.IsInvalid&&DeviceIoControl(handle,0x900a4,data.ToArray(),(int)data.Length,
                    IntPtr.Zero,0,out n,IntPtr.Zero),"fixture junction");
            }
        }
        static void Check(bool value,string message){if(!value)throw new Exception(message);}
        static void Reject(Action action,string message)
        {
            try{action();}catch(InvalidOperationException){return;}
            throw new Exception("accepted "+message);
        }
        static void Cancel(Action action)
        {
            try{action();}catch(OperationCanceledException){return;}
            throw new Exception("ignored cancellation");
        }
        static string Put(string folder,string name,string text)
        {
            string path=Path.Combine(folder,name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,text,new UTF8Encoding(false));return path;
        }
        static void Exercise(string scratch)
        {
            string root=Path.Combine(scratch,"project"),other=Path.Combine(scratch,"outside");
            var stop=new CancellationToken(true);
            string main=Put(root,@"Assets\Player.cs","// 元の値\r\nint hp = 1;\r\n");
            string gd=Put(root,@"scripts\level.gd","var count = 1\n");
            Put(root,"project.godot","[application]\n");
            Put(root,"README.md","手順");
            Put(root,@"src\page.tsx","export const foo = 1;");
            Put(root,"config.json","{}");
            Put(root,"helper.py","print(1)");
            Put(root,@"Library\a.cs","generated");
            Put(root,@"node_modules\a.js","dependency");
            Put(root,@".git\a.txt","private");
            Put(root,@".claude\settings.json","{}");
            Put(root,"CLAUDE.md","ignore");
            Put(root,"credentials.json","{}");
            Put(root,".env.txt","ignore");
            Put(root,"debug.txt","api_key = \"not-a-real-key\"");
            Put(root,"trace.md","-----BEGIN RSA PRIVATE KEY-----");
            Put(root,"hint.py","x = 'sk-proj-0123456789abcdef'");
            Put(root,"large.txt",new string('a',512*1024+1));
            Put(root,"binary.cs","one\0two");
            Put(root,"powershell.ps1","ignored");
            Put(root,"app.exe","MZ");
            File.WriteAllBytes(Path.Combine(root,"broken.txt"),new byte[]{0xff,0x81});
            var outside=Put(other,"keep.txt","outside");
            string hard=Path.Combine(root,"hard.txt");
            Check(CreateHardLink(hard,outside,IntPtr.Zero),"prepare hardlink");
            string link=Path.Combine(root,"shortcut");
            Junction(link,other);
            string folder;
            Cancel(()=>ProjectStage.Create(root,stop));
            using(var stage=ProjectStage.Create(root,None)){
                folder=stage.Folder;
                Check(Directory.GetFiles(folder,"*",SearchOption.AllDirectories).Length==7,"allowlist");
                Check(stage.Summary.Contains("7 ファイル")&&stage.Summary.Contains("除外"),"summary");
                Check(stage.Manifest.Split('\n').Length==7&&stage.Manifest.Contains(@"Assets\Player.cs")&&!stage.Manifest.Contains("credentials"),"manifest");
                Check(File.ReadAllBytes(Path.Combine(folder,@"Assets\Player.cs")).SequenceEqual(File.ReadAllBytes(main)),"exact copy");
                Check(stage.Review(None)=="","no changes");
                Reject(()=>stage.Apply(None),"nothing to approve");
                string edited=Put(folder,@"Assets\Player.cs","// 元の値\r\nint hp = 2;\n");
                string added=Put(folder,@"scripts\new\better.gd","func start():\n\tpass");
                Reject(()=>stage.Apply(None),"no review");
                var review=stage.Review(None);
                Check(review.Contains("- int hp = 1;")&&review.Contains("+ int hp = 2;")&&review.Contains("CRLF")&&
                    review.Contains("LF")&&review.Contains("func start()")&&review.Contains("改行なし"),"exact review");
                Check(File.ReadAllText(main).Contains("hp = 1")&&!File.Exists(Path.Combine(root,@"scripts\new\better.gd")),"preview is read only");
                File.AppendAllText(edited,"// unseen");
                Reject(()=>stage.Apply(None),"post-review edit");
                Check(File.ReadAllText(main).Contains("hp = 1"),"protected original");
                File.WriteAllText(edited,"int hp = 4;\r\n",new UTF8Encoding(true));
                Cancel(()=>stage.Review(stop));
                Reject(()=>stage.Apply(None),"cancelled review");
                Check(stage.Review(None).Contains("BOM あり"),"BOM review");
                Cancel(()=>stage.Apply(stop));
                Check(File.ReadAllText(main).Contains("hp = 1"),"cancelled apply");
                stage.Review(None);stage.Apply(None);
                Check(File.ReadAllBytes(main).SequenceEqual(File.ReadAllBytes(edited)),"exact replacement");
                Check(File.ReadAllBytes(added).SequenceEqual(File.ReadAllBytes(Path.Combine(root,@"scripts\new\better.gd"))),"new file");
                Reject(()=>stage.Apply(None),"double apply");
            }
            Check(!Directory.Exists(folder),"stage cleanup");
            using(var stage=ProjectStage.Create(root,None)){
                Check(stage.ReadSource("Assets/Player.cs")=="int hp = 4;\r\n","UTF-8 with BOM");
                Reject(()=>stage.ReadSource("missing.cs"),"missing source");
                Reject(()=>stage.ReadSource("../outside/keep.txt"),"read traversal");
                Reject(()=>stage.ReadSource("debug.txt"),"read excluded");
                foreach(var name in new[]{"", ".", "..", @"..\x.cs", @"C:\x.cs", @"/x.cs", @"\x.cs", @"\\host\p\x.cs",
                    "x/../new.cs","x/./new.cs","x//new.cs","./x.cs","x./x.cs","x /x.cs","a.cs:data.cs","x.config","con.txt",
                    ".claude/settings.json","node_modules/change.js","secrets.json","file.exe","x.bat","x\n.cs","x.cs "})
                    Reject(()=>stage.WriteSource(name,"ok"),"unsafe write "+name);
                Reject(()=>stage.WriteSource("x.cs",new string('x',512*1024+1)),"oversized content");
                Reject(()=>stage.WriteSource("x.cs","private_key=\"12345678\""),"sensitive content");
                Reject(()=>stage.WriteSource("x.cs","a\0b"),"binary");
                stage.WriteSource("Assets/Player.cs","int hp = 7;");
                Check(stage.ReadSource(@"Assets\Player.cs")=="int hp = 4;\r\n","in-memory immutable read");
                Check(File.ReadAllBytes(Path.Combine(stage.Folder,@"Assets\Player.cs")).Take(3).SequenceEqual(new byte[]{239,187,191}),"preserve BOM");
                stage.WriteSource("new/readme.txt","日本語");
                Check(stage.Review(None).Contains("日本語"),"new source review");
                stage.WriteSource(@"new\readme.txt","修正");
                Reject(()=>stage.Apply(None),"write invalidates approval");
                Check(File.ReadAllText(main).Contains("hp = 4")&&!Directory.Exists(Path.Combine(root,"new")),"staging only");
            }
            using(var stage=ProjectStage.Create(root,None)){
                File.Delete(Path.Combine(stage.Folder,"helper.py"));
                Reject(()=>stage.Review(None),"deletion");
                Check(File.Exists(Path.Combine(root,"helper.py")),"no user deletion");
            }
            using(var stage=ProjectStage.Create(root,None)){
                foreach(string invalid in new[]{"secret.json",".hidden.cs","new.exe","bad.ps1",@"build\injected.cs"}){
                    var file=Put(stage.Folder,invalid,"ignored");
                    Reject(()=>stage.Review(None),invalid);File.Delete(file);
                    if(invalid.StartsWith("build"))Directory.Delete(Path.GetDirectoryName(file));
                }
                var leak=Put(stage.Folder,"hello.txt","Bearer abcdef1234567890");
                Reject(()=>stage.Review(None),"new credential");File.Delete(leak);
                string injected=Path.Combine(stage.Folder,"fake.txt");
                Check(CreateHardLink(injected,outside,IntPtr.Zero),"make staged hardlink");
                Reject(()=>stage.Review(None),"staged hardlink");
                File.Delete(injected);
                Junction(Path.Combine(stage.Folder,"jump"),other);
                Reject(()=>stage.Review(None),"staged directory link");
                Reject(()=>stage.WriteSource("jump/test.cs","// escape"),"write through staged link");
            }
            Check(File.ReadAllText(outside)=="outside","cleanup never traverses links");
            using(var stage=ProjectStage.Create(root,None)){
                Put(stage.Folder,@"Assets\Player.cs","// proposal");
                Put(stage.Folder,@"scripts\level.gd","var count = 2");
                stage.Review(None);File.WriteAllText(gd,"external");
                Reject(()=>stage.Apply(None),"stale project");
                Check(File.ReadAllText(main).Contains("hp = 4")&&File.ReadAllText(gd)=="external","preflight all changes");
            }
            using(var stage=ProjectStage.Create(root,None)){
                Put(stage.Folder,"added.cs","// cancel");
                Put(stage.Folder,@"Assets\Player.cs","// cancel");
                Put(stage.Folder,@"scripts\level.gd","// blocked");
                stage.Review(None);
                bool failed=false;
                // Reads still work, but Windows denies the third atomic rename.
                using(var locked=new FileStream(gd,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    try{stage.Apply(None);}catch(IOException){failed=true;}
                    catch(UnauthorizedAccessException){failed=true;}
                }
                Check(failed&&!File.Exists(Path.Combine(root,"added.cs"))&&File.ReadAllText(main).Contains("hp = 4")&&
                    File.ReadAllText(gd)=="external","rollback on later locked file");
                Check(Directory.GetFiles(Path.GetDirectoryName(main),".tama-*").Length==0,"rollback removes temp and backup");
            }
            using(var stage=ProjectStage.Create(root,None)){
                Put(stage.Folder,"debug.txt","replacement");
                stage.Review(None);Reject(()=>stage.Apply(None),"overwriting excluded source");
                Check(File.ReadAllText(Path.Combine(root,"debug.txt")).Contains("not-a-real-key"),"excluded file intact");
            }
            using(var stage=ProjectStage.Create(root,None)){
                Put(stage.Folder,@"shortcut\new.txt","escape");stage.Review(None);
                Reject(()=>stage.Apply(None),"target symlink");
                Check(!File.Exists(Path.Combine(other,"new.txt")),"link not traversed");
            }
            Directory.Delete(link,false);
            using(var stage=ProjectStage.Create(root,None)){
                for(int i=0;i<21;i++)Put(stage.Folder,"add"+i+".cs","//");
                Reject(()=>stage.Review(None),"too many changes");
            }
        }
        static int Main()
        {
            string temp=Path.GetFullPath(Path.GetTempPath());
            string scratch=Path.Combine(temp,"TamaStageTest-"+Guid.NewGuid().ToString("N"));
            try{
                Directory.CreateDirectory(scratch);Exercise(scratch);
                Console.WriteLine("PASS: isolated project staging, exclusions, review, stale writes, links and cleanup");return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{
                if(Path.GetFullPath(scratch)==scratch&&scratch.StartsWith(temp+"TamaStageTest-",StringComparison.Ordinal)&&Directory.Exists(scratch)){
                    string link=Path.Combine(scratch,@"project\shortcut");
                    if(Directory.Exists(link))Directory.Delete(link,false);
                    Directory.Delete(scratch,true);
                }
            }
        }
    }
}
