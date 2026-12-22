using Zinc.Input;

namespace Zinc.Commands;

/// <summary>An entry in the command palette.</summary>
/// <param name="Id">Stable history key, or null for transient entries like open tabs and answers to a prompt.</param>
/// <param name="Title">What the user searches and sees, e.g. "Split right: Git Bash".</param>
/// <param name="Shortcut">Key chord shown on the right, if the command has one.</param>
/// <param name="Run">What happens when it's chosen.</param>
/// <param name="Icon">What the palette shows before the title (the app's own type, such as a profile).</param>
/// <param name="IsTab">A tab in the tab switcher ("@").</param>
/// <param name="AsksArgument">Choosing it keeps the palette open to ask for its argument (its title ends in "…").</param>
/// <param name="SearchWords">
/// Other words that find it, not shown ("font size" for "Zoom in"). A match there ranks below title matches.
/// </param>
public sealed record PaletteCommand(string? Id, string Title, string? Shortcut, Action Run, object? Icon = null,
    bool IsTab = false, bool AsksArgument = false, string? SearchWords = null)
{
    public static PaletteCommand ForAction(ActionInvocation action, string? shortcut, Action run,
        bool paneTabs = true, string? title = null, bool asksArgument = false)
    {
        var standard = Actions.Title(action, paneTabs);
        var words = Actions.SearchWords(action);
        if (title != null && title != standard)
        {
            words = words == null ? standard : $"{standard} {words}";
        }

        return new(Actions.Format(action), title ?? standard, shortcut, run, AsksArgument: asksArgument, SearchWords: words);
    }

    public static PaletteCommand ForProfile(ActionInvocation action, Profile profile, string? shortcut, Action run) =>
        new($"{Actions.Format(action)} {profile.Id}", $"{Actions.Title(action)}: {profile.Name}", shortcut, run, Icon: profile);
}

/// <summary>A command that matched a query, with the matched character positions.</summary>
public sealed record PaletteMatch(PaletteCommand Command, int Score, int[] Positions, bool Recent = false);

public static class CommandFilter
{
    /// <summary>How many recent commands lead the list when nothing is typed.</summary>
    public const int RecentShown = 5;

    /// <summary>
    /// Matching commands, best first. An empty query keeps the original order (so the
    /// caller controls how the full list reads), and so do ties. With <paramref name="recent"/>,
    /// an empty query starts with the recently used commands, and a typed one ranks them a
    /// little higher.
    /// </summary>
    public static IReadOnlyList<PaletteMatch> Filter(IEnumerable<PaletteCommand> commands, string query, RecentCommands? recent = null)
    {
        var matches = new List<(PaletteMatch Match, int Order)>();
        var order = 0;
        foreach (var command in commands)
        {
            var score = FuzzyMatch.Score(query, command.Title, out var positions);
            if (score == null && command.SearchWords != null && FuzzyMatch.Score(query, command.SearchWords, out _) is { } other)
            {
                // Found by its other words, so nothing in the title is highlighted and it ranks below title matches.
                score = other - 1_000_000;
                positions = [];
            }

            if (score is { } found)
            {
                var rank = command.Id is { } id ? recent?.Rank(id) : null;
                matches.Add((new PaletteMatch(command, found + Boost(rank), positions, rank != null), order));
            }

            order++;
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            return matches.OrderByDescending(m => m.Match.Score).ThenBy(m => m.Order).Select(m => m.Match).ToList();
        }

        // With nothing typed, the few most recent come first (most recent on top), then everything in order.
        var leading = matches.Where(m => m.Match.Recent)
            .OrderBy(m => recent!.Rank(m.Match.Command.Id!))
            .Take(RecentShown)
            .Select(m => m.Match)
            .ToList();
        return leading.Concat(matches.Select(m => m.Match with { Recent = false }).Where(m => !leading.Any(l => l.Command == m.Command))).ToList();
    }

    /// <summary>
    /// Ranking help for a recent command: about a letter's worth of match quality for the most
    /// recent, fading down the list, so a clearly better match still wins.
    /// </summary>
    private static int Boost(int? rank) => rank is { } r ? Math.Max(100, 600 - r * 25) : 0;
}

/// <summary>
/// Recently run palette commands, most recent first, by ID. Shared by every window and saved
/// with the session.
/// </summary>
public sealed class RecentCommands
{
    public const int Capacity = 30;

    private readonly List<string> _ids = [];

    public RecentCommands(IEnumerable<string>? ids = null)
    {
        foreach (var id in ids ?? [])
        {
            if (!_ids.Contains(id) && _ids.Count < Capacity)
            {
                _ids.Add(id);
            }
        }
    }

    /// <summary>Most recent first.</summary>
    public IReadOnlyList<string> Ids => _ids;

    /// <summary>0 for the most recent, or null if it isn't recent.</summary>
    public int? Rank(string id)
    {
        var i = _ids.IndexOf(id);
        return i < 0 ? null : i;
    }

    public void Note(string id)
    {
        _ids.Remove(id);
        _ids.Insert(0, id);
        if (_ids.Count > Capacity)
        {
            _ids.RemoveAt(_ids.Count - 1);
        }
    }
}
