using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace Zinc.Terminal;

/// <summary>The answer to the clipboard permission prompt.</summary>
public enum ClipboardReadAnswer
{
    Deny,
    Once,
    InThisTab,
}

/// <summary>Clipboard helpers, kept out of the unsafe control class so they can await.</summary>
public static partial class ClipboardText
{
    public static void Set(string text, string? html = null)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            if (html != null)
            {
                // Next to the text, so each app pastes what it understands (Word and Outlook the colors, editors the text).
                package.SetHtmlFormat(HtmlFormatHelper.CreateHtmlFormat(html));
            }

            Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            // The clipboard can be transiently locked by another process.
            Log.Write($"clipboard set failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Pastes the clipboard's text into <paramref name="session"/>, asking first when
    /// <see cref="PasteCheck"/> says to (lines that would run as commands, a large paste).
    /// </summary>
    public static async void PasteInto(TerminalSession session, Config config, Microsoft.UI.Xaml.XamlRoot? root)
    {
        // Code after an await resumes as queued work, where an exception would end the app.
        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text))
            {
                return;
            }

            await Paste(session, config, root, await content.GetTextAsync());
        }
        catch (Exception ex)
        {
            // The clipboard can be transiently locked by another process, and a dialog may already be open.
            Log.Write($"paste failed: {ex.Message}");
        }
    }

    private static async Task Paste(TerminalSession session, Config config, Microsoft.UI.Xaml.XamlRoot? root, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var concern = PasteCheck.Concern(text, session.GetMode(Zinc.Ghostty.GhosttyMode.BracketedPaste),
            config.PasteWarning, config.LargePasteWarning);
        Log.Write($"paste: {PasteCheck.Lines(text)} line(s), {(concern is { } c ? $"asks ({c})" : "no question")}");
        if (concern is { } why && (root == null || !await ConfirmPaste(text, why, root)))
        {
            return;
        }

        session.Paste(text);
    }

    /// <summary>Asks before a paste, showing its start. Cancel is the default where lines would run.</summary>
    private static async Task<bool> ConfirmPaste(string text, PasteConcern why, Microsoft.UI.Xaml.XamlRoot root)
    {
        var lines = PasteCheck.Lines(text);
        var lineTitle = lines == 1 ? "Paste 1 line?" : $"Paste {lines} lines?";
        var kb = Math.Max(1, System.Text.Encoding.UTF8.GetByteCount(text) / 1024);
        var (title, message) = why switch
        {
            PasteConcern.CouldRunCommands => (lineTitle,
                "Line breaks act like pressing Enter, so commands may run immediately."),
            PasteConcern.MultipleLines => (lineTitle, lines == 1
                ? "The paste includes a line break at the end."
                : $"The program will receive all {lines} lines as a single paste."),
            _ => ($"Paste {kb} KB?", "You can't cancel a paste once it starts."),
        };

        // The first lines, as they'll arrive.
        var shown = string.Join('\n', text.Replace("\r\n", "\n").Split('\n').Take(24));
        var preview = new Microsoft.UI.Xaml.Controls.ScrollViewer
        {
            MaxHeight = 220,
            HorizontalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto,
            Content = new Microsoft.UI.Xaml.Controls.TextBlock
            {
                Text = shown,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas"),
                FontSize = 12,
                IsTextSelectionEnabled = true,
            },
        };
        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = new Microsoft.UI.Xaml.Controls.StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new Microsoft.UI.Xaml.Controls.TextBlock { Text = message, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap },
                    new Microsoft.UI.Xaml.Controls.Border
                    {
                        Child = preview,
                        Padding = new Microsoft.UI.Xaml.Thickness(10, 8, 10, 8),
                        CornerRadius = new Microsoft.UI.Xaml.CornerRadius(4),
                        Background = (Microsoft.UI.Xaml.Media.Brush)Microsoft.UI.Xaml.Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                    },
                },
            },
            PrimaryButtonText = title.TrimEnd('?'),
            CloseButtonText = "Cancel",
            DefaultButton = why == PasteConcern.CouldRunCommands
                ? Microsoft.UI.Xaml.Controls.ContentDialogButton.Close
                : Microsoft.UI.Xaml.Controls.ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync() == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary;
    }

    /// <summary>
    /// Asks whether a program in a pane may read the clipboard (<c>clipboard-read = ask</c>),
    /// showing what it would get. Deny is the default. Any failure (no window, another question
    /// open) answers deny.
    /// </summary>
    public static async void AskToRead(Microsoft.UI.Xaml.XamlRoot? root, string? command, TaskCompletionSource<ClipboardReadAnswer> answer)
    {
        try
        {
            if (root == null)
            {
                answer.TrySetResult(ClipboardReadAnswer.Deny);
                return;
            }

            var clipboard = ReadNow();
            var text = clipboard ?? "";
            var lines = text.Replace("\r\n", "\n").Split('\n');
            var shown = string.Join('\n', lines.Take(6));
            if (shown.Length > 400)
            {
                shown = shown[..400] + "…";
            }

            static Microsoft.UI.Xaml.Controls.TextBlock Paragraph(string message) => new()
            {
                Text = message,
                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
            };

            var content = new Microsoft.UI.Xaml.Controls.StackPanel { Spacing = 12 };
            content.Children.Add(Paragraph("A program in this tab wants to read your clipboard."));
            if (!string.IsNullOrWhiteSpace(command))
            {
                var running = Paragraph($"Running command: {command}");
                running.MaxLines = 3;
                running.TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis;
                content.Children.Add(running);
            }
            content.Children.Add(text.Length == 0
                ? Paragraph(clipboard == null ? "Zinc couldn't preview your clipboard." : "There's no text on your clipboard.")
                : Preview(shown + (lines.Length > 6 ? "\n…" : "")));
            content.Children.Add(Paragraph("Allowing access for this tab also lets other programs in it read your clipboard, including programs running over SSH."));
            var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
            {
                XamlRoot = root,
                Title = "Allow access to your clipboard?",
                Content = content,
                PrimaryButtonText = "Allow once",
                SecondaryButtonText = "Allow in this tab",
                CloseButtonText = "Don't allow",
                DefaultButton = Microsoft.UI.Xaml.Controls.ContentDialogButton.Close,
            };
            var result = await dialog.ShowAsync();
            answer.TrySetResult(result switch
            {
                Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary => ClipboardReadAnswer.Once,
                Microsoft.UI.Xaml.Controls.ContentDialogResult.Secondary => ClipboardReadAnswer.InThisTab,
                _ => ClipboardReadAnswer.Deny,
            });
        }
        catch (Exception ex)
        {
            Log.Write($"clipboard read question failed: {ex.Message}");
            answer.TrySetResult(ClipboardReadAnswer.Deny);
        }
    }

    /// <summary>Text as it would arrive, in the terminal's font, on a card.</summary>
    private static Microsoft.UI.Xaml.Controls.Border Preview(string text) => new()
    {
        Child = new Microsoft.UI.Xaml.Controls.ScrollViewer
        {
            MaxHeight = 220,
            HorizontalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto,
            Content = new Microsoft.UI.Xaml.Controls.TextBlock
            {
                Text = text,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas"),
                FontSize = 12,
                IsTextSelectionEnabled = true,
            },
        },
        Padding = new Microsoft.UI.Xaml.Thickness(10, 8, 10, 8),
        CornerRadius = new Microsoft.UI.Xaml.CornerRadius(4),
        Background = (Microsoft.UI.Xaml.Media.Brush)Microsoft.UI.Xaml.Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
    };

    /// <summary>
    /// The clipboard's text, read synchronously on any thread (for OSC 52 reads, which must be
    /// answered before the terminal continues parsing). Empty if it holds no text, and null if it
    /// can't be opened or read.
    /// </summary>
    public static string? ReadNow()
    {
        // Tests stand in for the clipboard, so they never read (or show) the user's own.
        if (Environment.GetEnvironmentVariable("ZINC_TEST_CLIPBOARD") is { } stand)
        {
            return stand;
        }

        const uint CfUnicodeText = 13;
        // Another process may hold the clipboard open for a moment.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (!OpenClipboard(0))
            {
                Thread.Sleep(10);
                continue;
            }

            try
            {
                var handle = GetClipboardData(CfUnicodeText);
                if (handle == 0)
                {
                    return "";
                }

                var ptr = GlobalLock(handle);
                try
                {
                    return ptr == 0 ? null : Marshal.PtrToStringUni(ptr);
                }
                finally
                {
                    GlobalUnlock(handle);
                }
            }
            finally
            {
                CloseClipboard();
            }
        }

        return null;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint handle);
}
