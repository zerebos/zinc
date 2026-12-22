using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace Zinc.Terminal;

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
        var (title, message) = why switch
        {
            PasteConcern.CouldRunCommands => (lineTitle,
                "Line breaks act like pressing Enter, so commands may run immediately."),
            PasteConcern.MultipleLines => (lineTitle, lines == 1
                ? "The paste includes a line break at the end."
                : $"The program will receive all {lines} lines as a single paste."),
            _ => (PasteCheck.LargeTitle(text), "You can't cancel a paste once it starts."),
        };

        var (shown, note) = PasteCheck.Preview(text, 24);
        var content = new Microsoft.UI.Xaml.Controls.StackPanel { Spacing = 12 };
        content.Children.Add(Paragraph(message));
        if (note != null)
        {
            content.Children.Add(Paragraph(note));
        }

        content.Children.Add(Preview(shown));
        var couldRunCommands = why == PasteConcern.CouldRunCommands;
        var pasteLabel = why == PasteConcern.Large ? "Paste" : title.TrimEnd('?');
        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
        {
            XamlRoot = root,
            Title = title,
            Content = content,
            PrimaryButtonText = couldRunCommands ? $"{pasteLabel} (Ctrl+Enter)" : pasteLabel,
            CloseButtonText = "Cancel",
            DefaultButton = couldRunCommands
                ? Microsoft.UI.Xaml.Controls.ContentDialogButton.Close
                : Microsoft.UI.Xaml.Controls.ContentDialogButton.Primary,
        };

        var confirmedByShortcut = false;
        if (couldRunCommands)
        {
            dialog.PreviewKeyDown += OnPasteKey;
            dialog.Closing += (_, _) => dialog.PreviewKeyDown -= OnPasteKey;
        }

        var result = await dialog.ShowAsync();
        return result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary || confirmedByShortcut;

        void OnPasteKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key != Windows.System.VirtualKey.Enter ||
                Zinc.Input.Keyboard.State.Capture() is not { Ctrl: true, Alt: false, Shift: false, Super: false })
            {
                return;
            }

            e.Handled = true;
            if (!e.KeyStatus.WasKeyDown)
            {
                confirmedByShortcut = true;
                dialog.Hide();
            }
        }
    }

    /// <summary>
    /// Asks whether a program in a pane may read the clipboard (<c>clipboard-read = ask</c>),
    /// showing what it would get. Deny is the default. Any failure (no window, another question
    /// open) answers deny.
    /// </summary>
    public static async void AskToRead(Microsoft.UI.Xaml.XamlRoot? root, string? command,
        string snapshot, ClipboardReadQuestion question)
    {
        try
        {
            if (root == null || question.Answer.IsCompleted)
            {
                question.Respond(ClipboardReadAnswer.Deny);
                return;
            }

            var (shown, note) = PasteCheck.Preview(snapshot, 6, 400);
            var content = new Microsoft.UI.Xaml.Controls.StackPanel { Spacing = 12 };
            content.Children.Add(Paragraph("A program in this tab wants to read your clipboard."));
            if (!string.IsNullOrWhiteSpace(command))
            {
                var running = Paragraph($"Running command: {command}");
                running.MaxLines = 3;
                running.TextTrimming = Microsoft.UI.Xaml.TextTrimming.CharacterEllipsis;
                content.Children.Add(running);
            }

            if (note != null)
            {
                content.Children.Add(Paragraph(note));
            }

            content.Children.Add(snapshot.Length == 0 ? Paragraph("There's no text on your clipboard.") : Preview(shown));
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
            var shownDialog = dialog.ShowAsync().AsTask();
            if (await Task.WhenAny(shownDialog, question.Answer) == question.Answer)
            {
                dialog.Hide();
            }

            var result = await shownDialog;
            question.Respond(result switch
            {
                Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary => ClipboardReadAnswer.Once,
                Microsoft.UI.Xaml.Controls.ContentDialogResult.Secondary => ClipboardReadAnswer.InThisTab,
                _ => ClipboardReadAnswer.Deny,
            });
        }
        catch (Exception ex)
        {
            Log.Write($"clipboard read question failed: {ex.Message}");
            question.Respond(ClipboardReadAnswer.Deny);
        }
    }

    private static Microsoft.UI.Xaml.Controls.TextBlock Paragraph(string message) => new()
    {
        Text = message,
        TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
    };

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
