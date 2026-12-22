namespace Zinc;

/// <summary>A null prompt means there's nothing to confirm. A null command name still counts as a running command.</summary>
public sealed record ClosePrompt(string Title, string Button, string? Message, IReadOnlyList<string?> Commands, int QuickCount = 0)
{
    public static ClosePrompt? ForTabs(string target, int tabs, IReadOnlyList<string?> running, bool severalTabs = true,
        int workspaces = 1)
    {
        if (running.Count == 0 && (!severalTabs || tabs < 2))
        {
            return null;
        }

        var title = target switch
        {
            "tab" => "Close this tab?",
            "tabs" => $"Close {tabs} tabs?",
            "workspaces" => $"Close {workspaces} workspaces and their {tabs} tabs?",
            _ when tabs == 1 => $"Close this {target}?",
            _ => $"Close this {target} and its {tabs} tabs?",
        };
        return new(title, $"Close {target}", running.Count == 0 ? null : Stops($"Closing the {target}", running.Count), running);
    }

    public static ClosePrompt? ForQuit(IEnumerable<string?> windows, IEnumerable<string?> quick, bool fresh, bool restart)
    {
        var commands = windows.ToList();
        var ordinary = commands.Count;
        commands.AddRange(quick);
        if (commands.Count == 0)
        {
            return null;
        }

        var (title, button) = restart ? ("Restart Zinc to install the update?", "Restart Zinc")
            : fresh ? ("Quit without saving windows?", "Quit without saving")
            : ("Quit Zinc?", "Quit Zinc");
        var message = Stops(restart ? "Restarting" : "Quitting", commands.Count);
        if (fresh)
        {
            message += " Zinc will start with a new window next time.";
        }

        return new(title, button, message, commands, commands.Count - ordinary);
    }

    private static string Stops(string action, int count) =>
        count == 1 ? $"{action} will stop this command." : $"{action} will stop these {count} commands.";
}
