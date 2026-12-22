namespace Zinc.Terminal;

/// <summary>
/// With <c>clipboard-read = ask</c>, a program's clipboard read waits (on the reader thread, the terminal
/// unlocked) while the window asks whether to allow it once, allow it in this tab, or deny it.
/// </summary>
public sealed partial class TerminalControl
{
    /// <summary>Cancelled when the pane closes, ending a question nobody will answer.</summary>
    private readonly CancellationTokenSource _closing = new();

    private static readonly TimeSpan ClipboardQuestionTimeout = TimeSpan.FromMinutes(5);

    private ClipboardReadAnswer AskToReadClipboard(string snapshot)
    {
        // The UI thread can't wait for its own dialog.
        if (DispatcherQueue.HasThreadAccess || _closing.IsCancellationRequested)
        {
            return ClipboardReadAnswer.Deny;
        }

        var question = new ClipboardReadQuestion();
        // A child of the running command may have made the request.
        if (!DispatcherQueue.SafeEnqueue(() => ClipboardText.AskToRead(XamlRoot, RunningCommand?.Text, snapshot, question)))
        {
            return ClipboardReadAnswer.Deny;
        }

        return question.Wait(ClipboardQuestionTimeout, _closing.Token);
    }
}
