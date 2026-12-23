using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace NagiDesk
{
    internal static class Notebook
    {
        const int Limit = 2400;
        const string Ink = "#292F4B", Muted = "#5B627D", Accent = "#444E7D", Page = "#FDFBF9";
        const string KeyWarning = "API キーらしき文字列を取り除いてください。";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        static string NoteId(int provider, int mode)
        {
            if (provider < 0 || provider > 7 || mode < 0 || mode > 1)
                throw new InvalidOperationException("会話の種類を確認してください。");
            return "memo-" + provider + "-" + mode;
        }

        static string FilePath(string id)
        {
            if (String.IsNullOrEmpty(id) || !Regex.IsMatch(id, @"\A[a-z0-9-]+\z"))
                throw new InvalidOperationException("保存項目の名前が正しくありません。");
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (String.IsNullOrEmpty(root)) throw new InvalidOperationException("保存先が見つかりません。");
            return Path.Combine(root, "NagiDesk", "private-" + id + ".bin");
        }

        // Binding the ciphertext to the item ID prevents a copied file from changing scopes.
        static byte[] Entropy(string id) { return Utf8.GetBytes("NagiDesk/" + id); }

        public static string LoadPrivate(string id)
        {
            byte[] plain = null;
            try
            {
                using (var file = File.OpenRead(FilePath(id)))
                {
                    if (file.Length == 0 || file.Length > 1024 * 1024) throw new InvalidDataException();
                    var data = new byte[(int)file.Length];
                    int at = 0;
                    while (at < data.Length)
                    {
                        int n = file.Read(data, at, data.Length - at);
                        if (n == 0) throw new EndOfStreamException();
                        at += n;
                    }
                    plain = ProtectedData.Unprotect(data, Entropy(id), DataProtectionScope.CurrentUser);
                    return Utf8.GetString(plain);
                }
            }
            catch (FileNotFoundException) { return ""; }
            catch (DirectoryNotFoundException) { return ""; }
            catch (Exception) { throw new InvalidOperationException("このユーザーで保存データを読み込めません。"); }
            finally { if (plain != null) Array.Clear(plain, 0, plain.Length); }
        }

        public static void SavePrivate(string id, string value)
        {
            string temporary = null;
            byte[] plain = null;
            try
            {
                string path = FilePath(id);
                if (value == null) throw new ArgumentNullException("value");
                if (value.Length == 0)
                {
                    try { File.Delete(path); } catch (DirectoryNotFoundException) { }
                    return;
                }

                plain = Utf8.GetBytes(value);
                byte[] data = ProtectedData.Protect(plain, Entropy(id), DataProtectionScope.CurrentUser);
                if (data.Length > 1024 * 1024) throw new InvalidDataException();
                string folder = Path.GetDirectoryName(path);
                Directory.CreateDirectory(folder);
                string candidate = Path.Combine(folder, Path.GetRandomFileName());
                using (var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    temporary = candidate;
                    file.Write(data, 0, data.Length);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                temporary = null;
            }
            catch (Exception) { throw new InvalidOperationException("保存先を更新できません。空き容量やアクセス権を確認してください。"); }
            finally
            {
                if (plain != null) Array.Clear(plain, 0, plain.Length);
                if (temporary != null) try { File.Delete(temporary); } catch (Exception) { }
            }
        }

        public static string Read(int provider, int mode)
        {
            string note = LoadPrivate(NoteId(provider, mode));
            if (note.Length > Limit || note.IndexOf('\0') >= 0 || Brain.LooksLikeApiKey(note))
                throw new InvalidOperationException("メモを読み込めません。内容を確認して保存し直してください。");
            return note;
        }

        static void Add(DockPanel host, UIElement child, Dock side)
        {
            DockPanel.SetDock(child, side);
            host.Children.Add(child);
        }

        public static bool Edit(Window owner, int provider, int mode, string lastPair)
        {
            string id = NoteId(provider, mode);
            string original = "";
            bool unreadable = false;
            try { original = Read(provider, mode); }
            catch (InvalidOperationException) { unreadable = true; }

            string service = new[] { "オフラインデモ", "OpenAI", "Claude Opus 5.5", "Codex", "GPT-Live", "Codex 直接通話",
                "Claude Opus 5.6 · API", "Opus 5.6 · 契約枠" }[provider];
            string topic = mode == 0 ? "日常" : "ゲーム制作";
            var dialog = new Window {
                Owner = owner, Title = "この会話のメモ", ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(428, SystemParameters.WorkArea.Width),
                Height = Math.Min(430, SystemParameters.WorkArea.Height),
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true, Background = Brushes.Transparent,
                FontFamily = Chat.Face, UseLayoutRounding = true
            };
            var layout = new DockPanel();
            dialog.Content = new Border {
                Child = layout, Margin = new Thickness(10), CornerRadius = new CornerRadius(17),
                Background = Chat.B(Page), BorderBrush = Chat.B("#CAC0CA"), BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = .18 }
            };
            var title = new DockPanel();
            Add(title, Chat.Label(service + "   ·   " + topic, 13, "#F1CC96", true), Dock.Right);
            title.Children.Add(Chat.Label("この会話のメモ", 18, Page, true));
            var header = new Border { Child = title, Background = Chat.B(Ink),
                Padding = new Thickness(18, 12, 18, 12), CornerRadius = new CornerRadius(16, 16, 0, 0) };
            header.MouseLeftButtonDown += delegate { if (Mouse.LeftButton == MouseButtonState.Pressed) dialog.DragMove(); };
            Add(layout, header, Dock.Top);
            var body = new DockPanel { Margin = new Thickness(18, 13, 18, 14) };
            layout.Children.Add(body);

            string notice = provider == 0
                ? "デモのメモはこの PC だけで使います。外部には送信しません。"
                : "次から、この AI で「" + topic + "」のメッセージを送るたび、メモも "
                  + (provider == 2 || provider == 6 ? "Anthropic" : provider == 3 ? "Codex 経由で OpenAI" : "OpenAI") + " に自動で送信します。";
            Add(body, Chat.Label(notice, 13, Ink), Dock.Top);
            var tools = new DockPanel { Margin = new Thickness(0, 11, 0, 8) };
            Add(body, tools, Dock.Top);
            var count = Chat.Label("", 12, Muted);
            Add(tools, count, Dock.Right);

            var field = new TextBox {
                Text = original, MaxLength = Limit, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                FontSize = 14, Foreground = Chat.B(Ink), BorderThickness = new Thickness(0), Background = Brushes.White
            };
            AutomationProperties.SetName(field, "メモの内容");
            var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 6, 0, 0) };
            Add(body, actions, Dock.Bottom);
            var hint = Chat.Label("", 12, Muted);
            hint.MinHeight = 34;
            Add(body, hint, Dock.Bottom);

            var clear = Chat.Btn("空にする", delegate {
                field.SelectAll();
                field.SelectedText = "";
                field.Focus();
            }, Page, Accent);
            Add(actions, clear, Dock.Left);
            var save = Chat.Btn("保存", delegate { }, Accent, Page);
            save.MinWidth = 84;
            Add(actions, save, Dock.Right);
            var cancel = Chat.Btn("キャンセル", delegate { dialog.DialogResult = false; });
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            Add(actions, cancel, Dock.Right);

            Action<string> warn = delegate(string text) { hint.Text = text; hint.Foreground = Chat.B("#A23D3C"); };
            Action update = delegate {
                string text = field.Text;
                bool empty = String.IsNullOrWhiteSpace(text);
                bool invalid = text.Length > Limit || Brain.LooksLikeApiKey(text);
                count.Text = text.Length + " / 2,400 文字";
                clear.IsEnabled = text.Length > 0;
                save.Content = empty && (unreadable || original.Length > 0) ? "削除する" : "保存";
                save.IsEnabled = !invalid && (unreadable || (empty ? "" : text) != original);
                hint.Foreground = Chat.B(Muted);
                hint.Text = "この PC に暗号化して保存します。";
                if (unreadable) warn("以前のメモを開けません。上書きか削除を選べます。");
                else if (empty && original.Length > 0) hint.Text = "「削除する」で保存済みのメモを消します。";
                if (invalid) warn(text.Length > Limit ? "2,400 文字以内にしてください。" : KeyWarning);
            };
            field.TextChanged += delegate { update(); };
            save.Click += delegate {
                string value = String.IsNullOrWhiteSpace(field.Text) ? "" : field.Text;
                if (value.Length > Limit || Brain.LooksLikeApiKey(value)) { update(); return; }
                try { SavePrivate(id, value); }
                catch (InvalidOperationException ex) { warn(ex.Message); return; }
                dialog.DialogResult = true;
            };
            var append = Chat.Btn("直近のやり取りを追加", delegate {
                if (Brain.LooksLikeApiKey(lastPair)) { warn(KeyWarning); return; }
                string extra = (field.Text.Length > 0 ? "\r\n\r\n" : "") + Regex.Replace(lastPair.Trim(), @"\r\n?|\n", "\r\n");
                if (field.Text.Length + extra.Length > Limit)
                {
                    warn("追加すると上限を超えます。必要な部分だけ貼り付けてください。");
                    return;
                }
                field.AppendText(extra);
                field.CaretIndex = field.Text.Length;
                field.Focus();
                field.ScrollToEnd();
            });
            append.IsEnabled = !String.IsNullOrWhiteSpace(lastPair);
            Add(tools, append, Dock.Left);
            var area = new Grid();
            area.Children.Add(field);
            var placeholder = Chat.Label(mode == 0 ? "好きな話題や、覚えておいてほしいこと…" : "決まったことや、次に試したいこと…", 13, Muted);
            placeholder.VerticalAlignment = VerticalAlignment.Top;
            placeholder.IsHitTestVisible = false;
            area.Children.Add(placeholder);
            var outline = new Border { Child = area, Padding = new Thickness(9), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Background = Brushes.White, BorderBrush = Chat.B("#CEC9DA") };
            body.Children.Add(outline);
            field.IsKeyboardFocusedChanged += delegate { outline.BorderBrush = Chat.B(field.IsKeyboardFocused ? Accent : "#CEC9DA"); };
            Action updateHint = delegate { placeholder.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            field.TextChanged += delegate { updateHint(); };
            updateHint();
            update();
            dialog.Loaded += delegate { field.Focus(); field.CaretIndex = field.Text.Length; };
            return dialog.ShowDialog() == true;
        }
    }
}
