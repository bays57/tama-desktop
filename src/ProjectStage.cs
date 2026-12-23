using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace NagiDesk
{
    // Only the disposable copy is exposed to the coding client. A review freezes
    // exact UTF-8 bytes. Apply never copies unchecked files from that directory.
    internal sealed class ProjectStage : IDisposable
    {
        const int MaxFiles=500, MaxFile=512*1024, MaxTotal=12*1024*1024, MaxChanges=20;
        const int MaxEntries=20000, MaxDepth=20, MaxReview=500000;
        static readonly StringComparer Names=StringComparer.OrdinalIgnoreCase;
        static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static readonly HashSet<string> Extensions=new HashSet<string>((
            ".cs .csproj .sln .fs .c .cpp .cc .cxx .h .hpp .java .kt .rs .go .swift .lua .py .rb "+
            ".js .jsx .ts .tsx .mjs .cjs .vue .svelte .css .scss .less .html .htm .json .jsonc "+
            ".md .txt .rst .toml .xml .yaml .yml .ini .xaml .gradle .kts "+
            ".gd .gdshader .gdshaderinc .godot .tscn .tres .shader .shadergraph .hlsl .cginc .glsl "+
            ".compute .asmdef .asmref .uxml .uss .unity .prefab .asset .anim .controller .inputactions"
        ).Split(' '),Names);
        static readonly HashSet<string> Ignored=new HashSet<string>((
            "bin obj build builds dist out target release debug vendor node_modules bower_components "+
            "Library Temp Logs UserSettings Cache DerivedDataCache Saved Intermediate PackagesCache "+
            "PackageCache __pycache__ venv env virtualenv coverage artifacts generated third_party "+
            "ThirdParty Pods export exports backup backups AppData System32 Windows"
        ).Split(' '),Names);
        static readonly Regex UnsafeName=new Regex(
            @"(?:^|[._\s-])(?:env|credentials?|secrets?|passwords?|tokens?|auth|cookies?|keystore|keys?|api[_-]?keys?|private[_-]?keys?|id_rsa|id_ed25519|pem|pfx|p12|local)(?:[._\s-]|$)"+
            @"|^(?:agents|claude|gemini)\.md$|^(?:google-services|service[-_]?account|appsettings).*\.json$"+
            @"|^(?:con|aux|prn|nul|com[1-9¹²³]|lpt[1-9¹²³])\s*(?:\.|$)|~\d",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex ExtraSecrets=new Regex(
            @"(?:\b(?:secret|pwd|password|passwd|access[_-]?key|private[_-]?key|accountkey|connectionstring|api[_-]?key)\b[""']?\s*[:=]\s*[""']?[^\s""',;}{]+)|://[^/\s:@]+:[^/\s@]+@",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(500));

        readonly string root;
        readonly Dictionary<string,byte[]> original=new Dictionary<string,byte[]>(Names);
        Dictionary<string,byte[]> approved;
        FileInfoNative rootInfo,stageInfo;
        bool disposed,applied;
        int omitted;
        public string Folder {get;private set;}
        public string Summary {get;private set;}
        public string Manifest {get{return String.Join(Environment.NewLine,original.Keys.OrderBy(name=>name,Names));}}

        ProjectStage(string path){root=path;}

        public static ProjectStage Create(string root,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(String.IsNullOrWhiteSpace(root)||!Regex.IsMatch(root,@"^[a-zA-Z]:[\\/]")||root.IndexOf(':',2)>=0)
                throw new InvalidOperationException("この PC にあるプロジェクトのフォルダーを選んでください。");
            var path=Path.GetFullPath(root).TrimEnd('\\');
            var temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
            if(path.Length<4||Names.Equals(path,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))||
               Names.Equals(path,temp)||temp.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)||
               !Allowed(Path.GetFileName(path),true))
                throw new InvalidOperationException("共有したいプロジェクトの専用フォルダーを選んでください。");
            var stage=new ProjectStage(path);
            try{
                using(var roots=new DirectoryPins()){
                    stage.rootInfo=roots.Pin(path);
                    roots.Pin(temp);
                    string folder=Path.Combine(temp,"TamaProject-"+Guid.NewGuid().ToString("N"));
                    if(!CreateDirectory(folder,IntPtr.Zero))throw new IOException();
                    stage.Folder=folder;stage.stageInfo=roots.Pin(folder);
                    stage.Scan(path,"",stage.original,true,token);
                    foreach(var item in stage.original){
                        token.ThrowIfCancellationRequested();
                        string target=Join(folder,item.Key);
                        roots.PinChild(folder,Path.GetDirectoryName(target),true);
                        WriteNew(target,item.Value);
                    }
                }
                stage.Summary="共有候補　"+stage.original.Count+" ファイル（UTF-8）　除外 "+stage.omitted+
                    " 件（フォルダー単位を含む）\n隠し項目・認証情報の疑いがあるもの・リンク・生成物・対象外の形式やサイズは除外します。";
                return stage;
            }catch(OperationCanceledException){stage.Dispose();throw;}
             catch(InvalidOperationException){stage.Dispose();throw;}
             catch(Exception){stage.Dispose();throw new InvalidOperationException("プロジェクトをコピーできませんでした。保存場所とアクセス権を確認してください。");}
        }

        static bool Allowed(string name,bool directory)
        {
            if(String.IsNullOrWhiteSpace(name)||name[0]=='.'||name!=name.Trim()||name.EndsWith(".")||
                name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||UnsafeName.IsMatch(name)||
                !SafeCharacters(name)||Attachment.ContainsCredentials(name))return false;
            return directory?!Ignored.Contains(name):Extensions.Contains(Path.GetExtension(name));
        }
        static bool SafeCharacters(string s)
        {
            foreach(char c in s)
                if((Char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t')||c=='\u2028'||c=='\u2029'||
                    (c>='\u202a'&&c<='\u202e')||(c>='\u2066'&&c<='\u2069'))return false;
            return true;
        }
        static string Join(string parent,string relative)
        {
            string path=Path.Combine(parent,relative);
            if(Path.IsPathRooted(relative)||!path.StartsWith(parent+"\\",StringComparison.OrdinalIgnoreCase)||
                !String.Equals(Path.GetFullPath(path),path,StringComparison.Ordinal))
                throw new InvalidOperationException("プロジェクト内のパスを確認できません。");
            return path;
        }

        string SourceName(string relative)
        {
            if(disposed||applied)throw new InvalidOperationException("この作業用コピーは終了しました。");
            if(String.IsNullOrWhiteSpace(relative)||relative.Length>240)
                throw new InvalidOperationException("プロジェクト内の相対パスを指定してください。");
            string path=relative.Replace('/','\\');
            var parts=path.Split('\\');
            if(parts.Length>MaxDepth||Folder.Length+path.Length+1>245||root.Length+path.Length+1>245)
                throw new InvalidOperationException("ファイルのパスが長すぎます。");
            for(int i=0;i<parts.Length;i++)
                if(!Allowed(parts[i],i<parts.Length-1))
                    throw new InvalidOperationException("対象外の名前、形式またはパスです。");
            return path;
        }
        public string ReadSource(string relative)
        {
            byte[] bytes;
            if(!original.TryGetValue(SourceName(relative),out bytes))
                throw new InvalidOperationException("共有対象に含まれないファイルです。");
            string text=Utf8.GetString(bytes);
            return text.Length>0&&text[0]=='\ufeff'?text.Substring(1):text;
        }
        public void WriteSource(string relative,string content)
        {
            approved=null;
            string name=SourceName(relative);
            byte[] old;
            bool existed=original.TryGetValue(name,out old);
            if(content==null||content.Length>MaxFile||!SafeText(content))
                throw new InvalidOperationException("内容またはサイズが共有条件に合いません。");
            string text=content.TrimStart('\ufeff');
            if(existed&&HasBom(old))text="\ufeff"+text;
            byte[] bytes;
            try{bytes=Utf8.GetBytes(text);}
            catch(EncoderFallbackException){throw new InvalidOperationException("UTF-8 に変換できません。");}
            if(bytes.Length>MaxFile)throw new InvalidOperationException("変更は 1 ファイル 512 KiB までです。");
            var changes=Changes(CancellationToken.None);
            byte[] staged;
            if(!changes.TryGetValue(name,out staged))staged=old;
            int total=original.Values.Sum(data=>data.Length);
            foreach(var change in changes){
                byte[] initial;
                total+=change.Value.Length-(original.TryGetValue(change.Key,out initial)?initial.Length:0);
            }
            if((!changes.ContainsKey(name)&&changes.Count>=MaxChanges)||total+bytes.Length-(staged==null?0:staged.Length)>MaxTotal)
                throw new InvalidOperationException("作業の上限を超えます。変更を小さく分けてください。");
            using(var pins=new DirectoryPins()){
                CheckIdentity(stageInfo,pins.Pin(Folder));
                string target=Join(Folder,name),dir=Path.GetDirectoryName(target);
                pins.PinChild(Folder,dir,true);
                var edit=new Write{Target=target,Old=staged,Next=bytes};
                CheckSource(edit);
                string temp=Path.Combine(dir,".tama-"+Guid.NewGuid().ToString("N")+".tmp");
                WriteNew(temp,bytes);
                try{
                    if(staged==null)File.Move(temp,target);
                    else File.Replace(temp,target,null);
                }finally{DeleteTemp(temp);}
            }
        }

        // Hold the selected root and each directory while walking. Only source
        // scans may skip unsafe entries. In the edited copy even one stops review.
        void Scan(string folder,string prefix,Dictionary<string,byte[]> result,bool source,CancellationToken token)
        {
            int entries=0,total=0;
            ScanDirectory(folder,prefix,result,source,token,0,ref entries,ref total);
        }
        void ScanDirectory(string folder,string prefix,Dictionary<string,byte[]> result,bool source,
            CancellationToken token,int depth,ref int entries,ref int total)
        {
            foreach(string path in Directory.EnumerateFileSystemEntries(folder)){
                token.ThrowIfCancellationRequested();
                if(++entries>MaxEntries)throw new InvalidOperationException("項目が多すぎます。小さなフォルダーを選んでください。");
                string name=Path.GetFileName(path);
                var attributes=File.GetAttributes(path);
                bool dir=(attributes&FileAttributes.Directory)!=0;
                if(!Allowed(name,dir)||(attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.Offline))!=0||
                    depth>=MaxDepth||path.Length>245||(!source&&(attributes&FileAttributes.ReparsePoint)!=0)){
                    Skip(source);continue;
                }
                string relative=Path.Combine(prefix,name);
                if(!String.Equals(path,Join(folder,name),StringComparison.Ordinal))throw new InvalidOperationException("パスを確認できません。");
                if(dir){
                    SafeFileHandle guard;
                    try{FileInfoNative info;guard=OpenChecked(path,true,out info);}
                    catch(InvalidOperationException){Skip(source);continue;}
                    using(guard)ScanDirectory(path,relative,result,source,token,depth+1,ref entries,ref total);
                }else{
                    byte[] bytes;
                    try{bytes=Read(path);}
                    catch(InvalidOperationException){Skip(source);continue;}
                    if(bytes==null){Skip(source);continue;}
                    total+=bytes.Length;
                    if(result.Count>=MaxFiles+(source?0:MaxChanges)||total>MaxTotal)
                        throw new InvalidOperationException("プロジェクトが大きすぎます。500 ファイル・合計 12 MiB 以内の範囲を選んでください。");
                    if(result.ContainsKey(relative))throw new InvalidOperationException("大文字と小文字だけが異なる名前は使えません。");
                    result.Add(relative,bytes);
                }
            }
        }
        void Skip(bool source)
        {
            if(!source)throw new InvalidOperationException("作業用コピーに対象外の項目があります。リンク、機密情報、UTF-8 以外、512 KiB を超えるファイルなどは反映できません。");
            omitted++;
        }
        static byte[] Read(string path)
        {
            FileInfoNative info;
            using(var pin=OpenChecked(path,false,out info))
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(file.Length>MaxFile)return null;
                var bytes=new byte[(int)file.Length];
                int n=0;
                while(n<bytes.Length){
                    int part=file.Read(bytes,n,bytes.Length-n);
                    if(part==0)throw new IOException();
                    n+=part;
                }
                try{
                    string text=Utf8.GetString(bytes);
                    if(!SafeText(text))return null;
                }catch(DecoderFallbackException){return null;}
                return bytes;
            }
        }
        static bool SafeText(string text)
        {
            try{return SafeCharacters(text)&&!Attachment.ContainsCredentials(text)&&!ExtraSecrets.IsMatch(text);}
            catch(RegexMatchTimeoutException){return false;}
        }
        static void WriteNew(string path,byte[] bytes)
        {
            bool created=false;
            try{
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;
                    file.Write(bytes,0,bytes.Length);file.Flush(true);
                }
            }catch{if(created)DeleteTemp(path);throw;}
        }

        Dictionary<string,byte[]> Changes(CancellationToken token)
        {
            if(disposed||applied)throw new InvalidOperationException("この作業用コピーは終了しました。");
            token.ThrowIfCancellationRequested();
            var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            using(var pins=new DirectoryPins()){
                CheckIdentity(stageInfo,pins.Pin(Folder));
                Scan(Folder,"",files,false,token);
            }
            foreach(var item in original){
                byte[] current;
                if(!files.TryGetValue(item.Key,out current))
                    throw new InvalidOperationException("削除や名前の変更は反映できません。元のファイルを残して編集してください。");
                if(item.Value.SequenceEqual(current))files.Remove(item.Key);
            }
            if(files.Count>MaxChanges)throw new InvalidOperationException("変更は一度に 20 ファイルまでです。作業を分けてください。");
            return files;
        }

        public string Review(CancellationToken token)
        {
            approved=null;
            var changes=Changes(token);
            var text=new StringBuilder();
            foreach(var pair in changes.OrderBy(p=>p.Key,Names)){
                token.ThrowIfCancellationRequested();
                byte[] old;
                bool added=!original.TryGetValue(pair.Key,out old);
                text.Append(added?"【追加】":"【変更】").AppendLine(pair.Key);
                var before=Lines(old??new byte[0]);var after=Lines(pair.Value);
                text.Append("UTF-8　").Append(added?"":Bom(old)+" → ").AppendLine(Bom(pair.Value));
                int start=0,a=before.Length,b=after.Length;
                while(start<a&&start<b&&before[start]==after[start])start++;
                while(a>start&&b>start&&before[a-1]==after[b-1]){a--;b--;}
                if(a!=start||b!=start){
                    text.Append("変更開始　").Append(start+1).AppendLine(" 行目");
                    for(int i=start;i<a;i++)Describe(text,"- ",before[i]);
                    for(int i=start;i<b;i++)Describe(text,"+ ",after[i]);
                }
                text.AppendLine();
            }
            approved=changes;
            return text.ToString();
        }
        static bool HasBom(byte[] bytes)
        {
            return bytes.Length>=3&&bytes[0]==239&&bytes[1]==187&&bytes[2]==191;
        }
        static string Bom(byte[] bytes){return HasBom(bytes)?"BOM あり":"BOM なし";}
        static string[] Lines(byte[] bytes)
        {
            string text=Utf8.GetString(bytes);
            if(text.Length>0&&text[0]=='\ufeff')text=text.Substring(1);
            return Regex.Split(text,@"(?<=\n)|(?<=\r)(?!\n)");
        }
        static void Describe(StringBuilder result,string mark,string line)
        {
            if(line.Length==0)return;
            string ending=line.EndsWith("\r\n",StringComparison.Ordinal)?"CRLF":line.EndsWith("\n",StringComparison.Ordinal)?"LF":
                line.EndsWith("\r",StringComparison.Ordinal)?"CR":"改行なし";
            result.Append(mark).Append(line.TrimEnd('\r','\n')).Append("  〈").Append(ending).AppendLine("〉");
            if(result.Length>MaxReview)throw new InvalidOperationException("差分が大きすぎて確認できません。変更を小さく分けてください。");
        }

        sealed class Write
        {
            public string Target,Temp,Backup;
            public byte[] Old,Next;
            public FileInfoNative Installed;
            public bool Committed;
        }
        static InvalidOperationException Stale()
        {
            return new InvalidOperationException("確認後にファイルが変わったか、同名のファイルがあります。コピーを作り直してください。");
        }
        static bool Exists(string path)
        {
            try{File.GetAttributes(path);return true;}
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
        }
        static void CheckSource(Write edit)
        {
            if(edit.Old==null){if(Exists(edit.Target))throw Stale();return;}
            if(!Exists(edit.Target)||(File.GetAttributes(edit.Target)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReadOnly|FileAttributes.Offline))!=0||
                !Matches(edit.Target,edit.Old))throw Stale();
        }
        static bool Matches(string path,byte[] expected)
        {
            var bytes=Read(path);
            return bytes!=null&&bytes.SequenceEqual(expected);
        }
        public void Apply(CancellationToken token)
        {
            var frozen=approved;approved=null;
            if(frozen==null||frozen.Count==0)throw new InvalidOperationException("先に変更内容を確認してください。");
            var now=Changes(token);
            if(now.Count!=frozen.Count||frozen.Any(p=>!now.ContainsKey(p.Key)||!now[p.Key].SequenceEqual(p.Value)))throw Stale();
            var writes=new List<Write>();
            using(var pins=new DirectoryPins()){
                CheckIdentity(rootInfo,pins.Pin(root));
                try{
                    foreach(var pair in frozen.OrderBy(p=>p.Key,Names)){
                        token.ThrowIfCancellationRequested();
                        var edit=new Write{Target=Join(root,pair.Key),Next=pair.Value};
                        original.TryGetValue(pair.Key,out edit.Old);
                        string dir=Path.GetDirectoryName(edit.Target);
                        pins.PinChild(root,dir,edit.Old==null);
                        CheckSource(edit);
                        string unique=Path.Combine(dir,".tama-"+Guid.NewGuid().ToString("N"));
                        if(edit.Old!=null)edit.Backup=unique+".bak";
                        WriteNew(unique+".tmp",edit.Next);edit.Temp=unique+".tmp";
                        writes.Add(edit);
                    }
                    foreach(var edit in writes){
                        token.ThrowIfCancellationRequested();
                        using(var pin=OpenChecked(edit.Temp,false,out edit.Installed))
                            if(!Matches(edit.Temp,edit.Next))throw Stale();
                        CheckSource(edit);
                        if(edit.Old==null)File.Move(edit.Temp,edit.Target);
                        else File.Replace(edit.Temp,edit.Target,edit.Backup);
                        edit.Committed=true;edit.Temp=null;
                        // A concurrent replacement in the final rename window
                        // must not silently discard the actual previous contents.
                        if(edit.Old!=null&&!Matches(edit.Backup,edit.Old))throw Stale();
                        if(!Matches(edit.Target,edit.Next))throw Stale();
                    }
                    applied=true;
                    foreach(var edit in writes)DeleteTemp(edit.Backup);
                }catch{
                    bool complete=true;
                    for(int i=writes.Count-1;i>=0;i--){
                        var edit=writes[i];
                        DeleteTemp(edit.Temp);
                        if(!edit.Committed)continue;
                        try{
                            FileInfoNative current;
                            using(var pin=OpenChecked(edit.Target,false,out current)){
                                CheckIdentity(edit.Installed,current);
                                if(!Matches(edit.Target,edit.Next))throw Stale();
                            }
                            if(edit.Backup==null)File.Delete(edit.Target);
                            else File.Replace(edit.Backup,edit.Target,null);
                        }catch{complete=false;}
                    }
                    if(!complete)throw new InvalidOperationException("一部を元に戻せませんでした。変更先と同じ場所の .tama-*.bak を確認してください。");
                    throw;
                }
            }
        }
        static void DeleteTemp(string path)
        {
            if(path!=null)try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        }

        // Pin each path component against rename while in use. Open reparse
        // points themselves. Only non-redirecting local cloud placeholders are
        // allowed, since OneDrive also tags ordinary synced project files.
        [StructLayout(LayoutKind.Sequential)]
        struct FileInfoNative
        {
            public FileAttributes Attributes;
            public uint CreatedLow,CreatedHigh,AccessLow,AccessHigh,WriteLow,WriteHigh,Volume,SizeHigh,SizeLow,Links,High,Low;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct TagInfo {public uint Attributes,Tag;}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,FileShare share,IntPtr security,uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateDirectory(string path,IntPtr security);
        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoNative info);
        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file,int kind,out TagInfo info,int size);
        static void CheckIdentity(FileInfoNative expected,FileInfoNative current)
        {
            if(expected.Volume!=current.Volume||expected.High!=current.High||expected.Low!=current.Low)throw Stale();
        }
        static SafeFileHandle OpenChecked(string path,bool dir,out FileInfoNative info)
        {
            // Include FILE_READ_DATA / FILE_LIST_DIRECTORY so share restrictions
            // apply (a metadata-only handle would not prevent replacement).
            var handle=CreateFile(path,0x81,dir?FileShare.ReadWrite:FileShare.Read,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
            TagInfo tag;
            if(handle.IsInvalid||!GetFileInformationByHandle(handle,out info)||
                ((info.Attributes&FileAttributes.Directory)!=0)!=dir||(!dir&&info.Links!=1)||
                (info.Attributes&FileAttributes.Offline)!=0||
                ((info.Attributes&FileAttributes.ReparsePoint)!=0&&
                    (!GetFileInformationByHandleEx(handle,9,out tag,8)||(tag.Tag&0xffff0fff)!=0x9000001a))){
                handle.Dispose();throw new InvalidOperationException("リンクまたはアクセスできない項目は使えません。");
            }
            return handle;
        }
        sealed class DirectoryPins : IDisposable
        {
            readonly Dictionary<string,FileInfoNative> entries=new Dictionary<string,FileInfoNative>(StringComparer.Ordinal);
            readonly List<SafeFileHandle> handles=new List<SafeFileHandle>();
            public FileInfoNative Pin(string path,bool create=false)
            {
                FileInfoNative info;
                if(entries.TryGetValue(path,out info))return info;
                string parent=Path.GetDirectoryName(path);
                if(parent!=null)Pin(parent,create);
                if(create&&!Exists(path)&&!CreateDirectory(path,IntPtr.Zero))throw Stale();
                handles.Add(OpenChecked(path,true,out info));entries.Add(path,info);return info;
            }
            public void PinChild(string root,string directory,bool create)
            {
                if(directory==root)return;
                if(!directory.StartsWith(root+"\\",StringComparison.Ordinal))throw Stale();
                string path=root;
                foreach(string component in directory.Substring(root.Length+1).Split('\\')){
                    if(!Allowed(component,true))throw Stale();
                    path=Join(path,component);
                    var info=Pin(path,create);
                    if((info.Attributes&(FileAttributes.Hidden|FileAttributes.System))!=0)throw Stale();
                }
            }
            public void Dispose(){foreach(var handle in handles)handle.Dispose();}
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;approved=null;original.Clear();
            if(Folder==null)return;
            try{
                using(var pins=new DirectoryPins()){
                    pins.Pin(Path.GetDirectoryName(Folder));
                    DeleteCopy(Folder,0);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
             catch(ArgumentException){}catch(NotSupportedException){}
        }
        void DeleteCopy(string path,int depth)
        {
            if(depth>MaxDepth+2)throw Stale();
            FileInfoNative info;
            using(var guard=OpenChecked(path,true,out info)){
                if(depth==0)CheckIdentity(stageInfo,info);
                if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw Stale();
                foreach(string child in Directory.EnumerateFileSystemEntries(path)){
                    if(!String.Equals(Join(path,Path.GetFileName(child)),child,StringComparison.Ordinal))throw Stale();
                    var attributes=File.GetAttributes(child);
                    if((attributes&FileAttributes.Directory)==0)File.Delete(child);
                    else if((attributes&FileAttributes.ReparsePoint)!=0)Directory.Delete(child,false);
                    else DeleteCopy(child,depth+1);
                }
            }
            Directory.Delete(path,false);
        }
    }
}
