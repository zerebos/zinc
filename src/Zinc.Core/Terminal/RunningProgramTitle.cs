namespace Zinc.Terminal;

/// <summary>
/// The titles the running command's program sets, and which of them may lead the tab and the pane header. A title leads
/// once it has lasted <see cref="ShellTitle.CommandLeadsAfter"/>, and while a newer one waits, the last one that led
/// stays. The wait keeps titles that arrive just before the prompt from flashing. pwsh sets the console's title again
/// after every native program exits, and cmd puts each command line in the title. The view forgets the titles when a
/// command starts and while the shell is at its prompt.
/// </summary>
public sealed class RunningProgramTitle
{
    private string? _latest;
    private DateTime _latestSet;
    private string? _held;

    /// <summary>Forgets the titles, for a new command or the prompt.</summary>
    public void Clear()
    {
        _latest = null;
        _held = null;
    }

    /// <summary>
    /// Records a title the running command's program set at <paramref name="now"/>. Setting the newest title again
    /// doesn't restart its wait.
    /// </summary>
    public void Set(string title, DateTime now)
    {
        if (title == _latest)
        {
            return;
        }

        if (HasLasted(now))
        {
            _held = _latest;
        }

        _latest = title;
        _latestSet = now;
    }

    /// <summary>The title that leads at <paramref name="now"/>, or null when none has lasted long enough yet.</summary>
    public string? Leading(DateTime now) => HasLasted(now) ? _latest : _held;

    /// <summary>How long until the newest title leads, or null when it already does or there's none.</summary>
    public TimeSpan? UntilNewestLeads(DateTime now) =>
        _latest != null && ShellTitle.UntilCommandLeads(_latestSet, now) is { } left && left > TimeSpan.Zero ? left : null;

    private bool HasLasted(DateTime now) => _latest != null && now - _latestSet >= ShellTitle.CommandLeadsAfter;
}
