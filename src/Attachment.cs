using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NagiDesk
{
    internal sealed class Attachment
    {
        private const string TextPatterns =
            "*.txt;*.log;*.md;*.cs;*.gd;*.json;*.js;*.ts;*.py;*.cpp;*.h;*.lua;*.csv;*.xml;*.shader;*.yaml;*.yml";
        private const string ImagePatterns = "*.png;*.jpg;*.jpeg";
        public const string Filter = "対応する資料|" + TextPatterns + ";" + ImagePatterns
            + "|テキスト・コード|" + TextPatterns + "|画像 (PNG・JPEG)|" + ImagePatterns;

        private const int TextLimit = 120 * 1024;
        private const int ImageLimit = 2 * 1024 * 1024;
        private const int LogChars = 12000;
        private const int LogLines = 80;
        private const string Sensitive = "認証情報が含まれる可能性があります。秘密情報を除いた資料を選んでください。";

        public string Name;
        public string Data;

        // Catch common accidental disclosures. This does not inspect the pixels of an image.
        private static readonly Regex SensitiveName = Pattern(
            @"(?:^|[._-])(?:env|credentials?|secrets?|passwords?|tokens?|api[_-]?keys?|private[_-]?keys?|id_rsa|id_ed25519)(?:[._-]|$)");
        private static readonly Regex SensitiveText = Pattern(
            @"(?<![a-z0-9])(?:sk-|gh[pousr]_|github_pat_|xox[baprs]-|AKIA|AIza)[a-z0-9_-]{12,}" +
            @"|eyJ[a-z0-9_-]{6,}\.[a-z0-9_-]{6,}\.[a-z0-9_-]{6,}" +
            @"|-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----" +
            @"|\bBearer[ \t]+[a-z0-9._~+/-]{8,}" +
            @"|(?:api[_-]?key|access[_-]?token|refresh[_-]?token|auth[_-]?token|client[_-]?secret|\btoken|\bpassword)[""']?[ \t]*[:=][ \t]*[""']?[^\s""',;}]{6,}");

        private static Regex Pattern(string pattern)
        {
            return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(500));
        }

        internal static bool ContainsCredentials(string text)
        {
            try { return SensitiveText.IsMatch(text); }
            catch (RegexMatchTimeoutException) { return true; }
        }

        private static string CheckedName(string path)
        {
            string name = Path.GetFileName(path);
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("添付するファイルを選んでください。");
            if (SensitiveName.IsMatch(name) || SensitiveText.IsMatch(name))
                throw new InvalidOperationException(Sensitive);
            return name;
        }

        private static byte[] ReadBytes(Stream stream, int count)
        {
            if (count == 0) throw new InvalidOperationException("空のファイルは添付できません。");
            var bytes = new byte[count];
            int pos = 0;
            while (pos < count)
            {
                int n = stream.Read(bytes, pos, count - pos);
                if (n == 0) throw new EndOfStreamException();
                pos += n;
            }
            return bytes;
        }

        private static Attachment CheckedText(string name, string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.IndexOf('\0') >= 0)
                throw new InvalidOperationException("本文のあるUTF-8のテキストを選んでください。");
            if (SensitiveText.IsMatch(text))
                throw new InvalidOperationException(Sensitive);
            return new Attachment { Name = name, Data = text };
        }

        public static Attachment LogTail(string path)
        {
            try
            {
                string name = CheckedName(path);
                string ext = Path.GetExtension(name).ToLowerInvariant();
                if (ext != ".log" && ext != ".txt")
                    throw new InvalidOperationException("ログは .log または .txt を選んでください。");

                byte[] bytes;
                long offset;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    // Snapshot a fixed range. Never follow new writes or allocate for the entire log.
                    long size = stream.Length;
                    int count = (int)Math.Min(size, LogChars * 4L);
                    offset = size - count;
                    stream.Seek(offset, SeekOrigin.Begin);
                    bytes = ReadBytes(stream, count);
                }

                int start = 0;
                if (offset == 0 && StartsWith(bytes, 0xef, 0xbb, 0xbf)) start = 3;
                if (offset != 0)
                    while (start < 3 && (bytes[start] & 0xc0) == 0x80) start++;
                // The last write may be partway through a UTF-8 sequence. Keep only complete
                // characters at EOF and reject malformed byte sequences inside the snapshot.
                var chars = new char[bytes.Length];
                int length = new UTF8Encoding(false, true).GetDecoder()
                    .GetChars(bytes, start, bytes.Length - start, chars, 0, false);
                return CheckedText(name, RecentLines(new string(chars, 0, length)));
            }
            catch (InvalidOperationException) { throw; }
            catch (DecoderFallbackException)
            {
                throw new InvalidOperationException("UTF-8形式のログを選んでください。");
            }
            catch (Exception)
            {
                throw new InvalidOperationException("ログを読み込めません。ファイルの状態を確認してください。");
            }
        }

        private static string RecentLines(string text)
        {
            // Preserve original CR, LF and CRLF separators. A trailing separator ends the
            // final line and does not itself add another empty line to the count.
            int minimum = Math.Max(0, text.Length - LogChars);
            int start = 0, lines = 0;
            for (int i = text.Length - 2; i >= 0; i--)
            {
                if (text[i] != '\n' && !(text[i] == '\r' && text[i + 1] != '\n')) continue;
                if (i + 1 < minimum) break;
                start = i + 1;
                if (++lines == LogLines) return text.Substring(start);
            }
            if (minimum == 0) return text;
            if (start > 0) return text.Substring(start);

            // A single oversized last line: check its available prefix before trimming it off.
            if (SensitiveText.IsMatch(text)) throw new InvalidOperationException(Sensitive);
            if (Char.IsLowSurrogate(text[minimum])) minimum++;
            return text.Substring(minimum);
        }

        public static Attachment Load(string path, bool demo)
        {
            try
            {
                string name = CheckedName(path);
                bool image = Brain.IsImage(name);
                if (image && demo)
                    throw new InvalidOperationException("デモでは画像を読めません。テキスト資料を選んでください。");
                string extension = Path.GetExtension(name).ToLowerInvariant();
                if (!image && Array.IndexOf(TextPatterns.Split(';'), "*" + extension) < 0)
                    throw new InvalidOperationException("対応するテキストかPNG・JPEG画像を選んでください。");

                byte[] bytes;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    long size = stream.Length;
                    if (size > (image ? ImageLimit : TextLimit))
                        throw new InvalidOperationException(image
                            ? "画像は2 MiB以内にしてください。"
                            : "テキストは120 KiB・30,000文字以内にしてください。");
                    bytes = ReadBytes(stream, (int)size);
                }

                if (image)
                {
                    bool valid = extension == ".png"
                        ? StartsWith(bytes, 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a)
                        : StartsWith(bytes, 0xff, 0xd8, 0xff);
                    if (!valid)
                        throw new InvalidOperationException("画像の形式と拡張子が一致しません。");
                    return new Attachment { Name = name, Data = Convert.ToBase64String(bytes) };
                }

                int start = StartsWith(bytes, 0xef, 0xbb, 0xbf) ? 3 : 0;
                string text = new UTF8Encoding(false, true).GetString(bytes, start, bytes.Length - start);
                if (text.Length > 30000)
                    throw new InvalidOperationException("テキストは30,000文字以内にしてください。");
                return CheckedText(name, text);
            }
            catch (InvalidOperationException) { throw; }
            catch (DecoderFallbackException)
            {
                throw new InvalidOperationException("テキストをUTF-8で保存してから選んでください。");
            }
            catch (Exception)
            {
                throw new InvalidOperationException("添付を読み込めません。ファイルの状態を確認してください。");
            }
        }

        private static bool StartsWith(byte[] bytes, params byte[] prefix)
        {
            if (bytes.Length < prefix.Length) return false;
            for (int i = 0; i < prefix.Length; i++)
                if (bytes[i] != prefix[i]) return false;
            return true;
        }
    }
}
