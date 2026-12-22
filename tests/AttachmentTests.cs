// Offline tests in a temporary directory, using generated data only.
// $test = Join-Path $env:TEMP 'NagiAttachmentTests.exe'
// & "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /codepage:65001 /r:System.Net.Http.dll /r:System.Web.Extensions.dll "/out:$test" src\Brain.cs src\Attachment.cs tests\AttachmentTests.cs
// if ($LASTEXITCODE -eq 0) { & $test }
using System;
using System.IO;
using System.Text;

namespace NagiDesk
{
    internal static class AttachmentTests
    {
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Failed: " + label);
        }

        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException ex)
            {
                Check(ex.InnerException == null && !ex.Message.Contains(Path.GetTempPath()) &&
                    !ex.Message.Contains("private-value"), "sanitized rejection");
                return;
            }
            throw new Exception("Expected rejection");
        }

        private static void Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "NagiFixtures-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "Player.LOG");
            string txt = Path.Combine(dir, "build.txt");
            try
            {
                foreach (var sep in new[] { "\n", "\r", "\r\n" })
                foreach (bool trailing in new[] { true, false })
                {
                    var rows = new string[103];
                    for (int i = 0; i < rows.Length; i++) rows[i] = "開始 " + i;
                    string suffix = trailing ? sep : "";
                    File.WriteAllText(path, String.Join(sep, rows) + suffix, new UTF8Encoding(true));
                    var a = Attachment.LogTail(path);
                    Check(a.Name == "Player.LOG" && a.Data == String.Join(sep, rows, 23, 80) + suffix,
                        "latest 80 complete lines and basename");
                }

                File.WriteAllText(txt, "先頭行\n末尾の行", new UTF8Encoding(true));
                Check(Attachment.LogTail(txt).Data == "先頭行\n末尾の行", "BOM");
                Check(Attachment.Load(txt, true).Data == "先頭行\n末尾の行", "regular attachment");
                File.WriteAllText(path, new string('x', 12000) + "\n次の行\n最終行");
                Check(Attachment.LogTail(path).Data == "次の行\n最終行", "leading partial line");
                File.WriteAllText(path, "\U0001F43E" + new string('q', 11999));
                Check(Attachment.LogTail(path).Data == new string('q', 11999), "surrogate boundary");
                File.WriteAllText(path, new string('あ', 500000) + "z");
                Check(Attachment.LogTail(path).Data == new string('あ', 11999) + "z", "multibyte seek and long line");
                Reject(() => Attachment.Load(path, false));

                using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    var prefix = Encoding.UTF8.GetBytes("一行目\n途中");
                    writer.Write(prefix, 0, prefix.Length);
                    writer.WriteByte(0xe3);
                    writer.WriteByte(0x81);
                    writer.Flush();
                    Check(Attachment.LogTail(path).Data == "一行目\n途中", "active writer and truncated character");
                    writer.WriteByte(0x82);
                    writer.Flush();
                    Check(Attachment.LogTail(path).Data == "一行目\n途中あ", "new snapshot");
                }
                foreach (var name in new[] { ".env.log", "source.cs" })
                {
                    string blocked = Path.Combine(dir, name);
                    File.WriteAllText(blocked, "plain text");
                    try { Reject(() => Attachment.LogTail(blocked)); }
                    finally { File.Delete(blocked); }
                }
                foreach (var body in new[] { "", " \r\n ", "\0", "token=private-value",
                    "sk-" + "ant-private-value-12345", "password=private-value" + new string('z', 12001) })
                {
                    File.WriteAllText(txt, body);
                    Reject(() => Attachment.LogTail(txt));
                }
                File.WriteAllBytes(txt, new byte[] { 0x61, 0xff, 0x62 });
                Reject(() => Attachment.LogTail(txt));
                Console.WriteLine("PASS: UTF-8 log snapshots, size and line limits, shared reads, privacy checks.");
            }
            finally
            {
                File.Delete(path);
                File.Delete(txt);
                Directory.Delete(dir);
            }
        }
    }
}
