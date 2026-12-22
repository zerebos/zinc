namespace Zinc.Terminal;

public enum ClipboardReadAnswer
{
    Deny,
    Once,
    InThisTab,
}

/// <summary>The reader waits for the dialog. Closing the tab or timing out settles the same question.</summary>
public sealed class ClipboardReadQuestion
{
    private readonly TaskCompletionSource<ClipboardReadAnswer> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<ClipboardReadAnswer> Answer => _answer.Task;

    public void Respond(ClipboardReadAnswer answer) => _answer.TrySetResult(answer);

    public ClipboardReadAnswer Wait(TimeSpan timeout, CancellationToken closing)
    {
        try
        {
            if (Answer.Wait(timeout, closing))
            {
                return Answer.Result;
            }
        }
        catch (OperationCanceledException)
        {
            // The tab closed.
        }

        Respond(ClipboardReadAnswer.Deny);
        return ClipboardReadAnswer.Deny;
    }
}
