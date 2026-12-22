using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Zinc.Settings;

namespace Zinc;

// The cards Settings builds itself instead of from a setting (SettingsCatalog.Cards). The catalog says which page and
// group each card belongs to. Pages add a group's cards through AddCards, and search adds one card through AddCard, so
// a search result is the same working card that its page shows.
internal sealed partial class SettingsWindow
{
    /// <summary>Adds the cards the catalog puts at the end of <paramref name="group"/> on <paramref name="section"/>'s page.</summary>
    private void AddCards(string section, string? group)
    {
        foreach (var card in SettingsCatalog.CardsIn(section, group))
        {
            AddCard(card);
        }
    }

    /// <summary>
    /// Builds <paramref name="card"/>, adds it to the page, and registers it so "Show in …" can go to it. Null when the
    /// card can't be built, which happens when Windows' default terminal can't be read.
    /// </summary>
    private Border? AddCard(SettingsCard card)
    {
        if (BuildCard(card.Id) is not { } built)
        {
            return null;
        }

        _page.Children.Add(built);
        _cards[(null, card.Key)] = (built, built); // going to it focuses the card's first control
        if (card.Id == SettingsCardId.SettingsBackup)
        {
            BackupStatus(); // the last export or import's outcome goes under its card, on General and in search results
        }
        else if (card.Id == SettingsCardId.Benchmark && _lastBenchmark is { } report)
        {
            _page.Children.Add(BenchmarkResults(report));
        }
        return built;
    }

    // There's no default arm, so a card with no case here fails the build (`CS8509`). `CS8524` only warns about values
    // that aren't cards, like `(SettingsCardId)42`, which nothing makes.
#pragma warning disable CS8524
    private Border? BuildCard(SettingsCardId id) => id switch
    {
        SettingsCardId.DefaultTerminal => DefaultTerminalCard(),
        SettingsCardId.DefaultProfile => DefaultProfileCard(),
        SettingsCardId.Environment => EnvironmentCard(null),
        SettingsCardId.ConfigFile => ConfigFileCard(),
        SettingsCardId.WelcomePage => WelcomePageCard(),
        SettingsCardId.SettingsBackup => BackupCard(),
        SettingsCardId.DebugLogFile => LogFileCard(),
        SettingsCardId.CrashLog => CrashLogCard(),
        SettingsCardId.Memory => MemoryCard(),
        SettingsCardId.Benchmark => BenchmarkCard(),
    };
#pragma warning restore CS8524

    /// <summary>A card's title and detail, with the title from <see cref="SettingsCatalog.Cards"/>.</summary>
    private static Border CatalogRow(SettingsCardId id, string detail, FrameworkElement? control) =>
        Row(SettingsCatalog.Card(id).Label, detail, control);

    /// <summary>A card's title and description, both from <see cref="SettingsCatalog.Cards"/>.</summary>
    private static Border CatalogRow(SettingsCardId id, FrameworkElement? control)
    {
        var card = SettingsCatalog.Card(id);
        return Row(card.Label, card.Description, control);
    }
}
