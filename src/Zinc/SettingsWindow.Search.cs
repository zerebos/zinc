using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Zinc.Input;
using Zinc.Settings;
using Windows.UI;

namespace Zinc;

// Search finds settings, the cards Settings builds itself (like "Default terminal app"), the switches under "Find shells
// on this PC", a profile's own settings ("font size ubuntu"), and key bindings. Each group of results says where it
// lives. Every result is a working card, and "Show in …" (or Enter, for the first result) goes to that card in its own
// page, scrolls it into view, focuses it, and flashes it.
internal sealed partial class SettingsWindow
{
    /// <summary>The cards on the page, by (profile, setting key), for going to one.</summary>
    private readonly Dictionary<(string? Profile, string Key), (Border Card, FrameworkElement Control)> _cards = [];

    /// <summary>Where each search result goes, in order (Enter takes the first).</summary>
    private readonly List<Action> _jumps = [];

    /// <summary>Set while the window changes section itself (not a selection by the user).</summary>
    private bool _navigating;

    /// <summary>Shows section <paramref name="id"/> (the ▾ menu's "About Zinc").</summary>
    public void ShowSection(string id) => GoTo(id, null, null);

    private static string SectionTitle(string id) => SettingsCatalog.Sections.First(s => s.Id == id).Title;

    private void SearchResults(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static bool All(string text, IEnumerable<string> words) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

        // Matching folds with a title of their own (like "Pane style") show whole, and matching settings show on their
        // own, each under the section it lives in. A setting inside a matching fold shows only in that fold.
        static string SectionOf(SettingFold fold) => SettingsCatalog.Find(fold.Children[0])!.Section;
        var folds = SettingsCatalog.Folds
            .Where(f => f.Title != null && FoldFor(f.Children[0]) == f && All($"{f.Title} {CodeText.Plain(f.Description ?? "")} {SectionTitle(SectionOf(f))}", words))
            .ToList();
        var inFolds = folds.SelectMany(f => f.Children).ToHashSet();
        var matching = ShownSettings.Concat(SettingsCatalog.Discovery.Where(Shown)) // the Profiles page's "Find shells on this PC" switches
            .Where(s => !inFolds.Contains(s.Key) && SettingsCatalog.MatchesSearch(s, words)).ToList();
        var cards = SettingsCatalog.Cards.Where(c => SettingsCatalog.MatchesSearch(c, words)).ToList();
        string? lastTitle = null; // the title of the group added last, so a profile's row joins a "Profiles" group that ends the page so far instead of starting another
        foreach (var section in SettingsCatalog.Sections)
        {
            var id = section.Id;
            var (sectionFolds, sectionSettings) = (folds.Where(f => SectionOf(f) == id).ToList(), matching.Where(s => s.Section == id).ToList());
            var sectionCards = cards.Where(c => c.Section == id).ToList();
            if (sectionFolds.Count == 0 && sectionSettings.Count == 0 && sectionCards.Count == 0)
            {
                continue;
            }

            var where = section.Title;
            _page.Children.Add(GroupTitle(where));
            lastTitle = where;
            foreach (var fold in sectionFolds)
            {
                var card = SettingFoldCard(fold);
                _page.Children.Add(card);
                AddGoTo(card, $"Show in {where}", () => GoTo(id, null, FoldKey(fold)));
            }

            foreach (var setting in sectionSettings)
            {
                var card = AddSettingCard(setting, null);
                AddGoTo(card, $"Show in {where}", () => GoTo(id, null, setting.Key));
            }

            foreach (var found in sectionCards)
            {
                if (AddCard(found) is { } card)
                {
                    AddGoTo(card, $"Show in {where}", () => GoTo(id, null, found.Key));
                }
            }
        }

        // A profile named in the query shows as the row that opens its page, or with its own values of the settings
        // the rest of the query matches ("font size ubuntu").
        foreach (var profile in _config.Profiles)
        {
            var named = words.Where(w => w.Length >= 2 &&
                (profile.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || profile.Id.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
            if (named.Count == 0)
            {
                continue;
            }

            var rest = words.Except(named, StringComparer.OrdinalIgnoreCase).ToList();
            var where = $"Profiles › {profile.Name}";
            if (rest.Count == 0)
            {
                if (lastTitle != "Profiles")
                {
                    _page.Children.Add(GroupTitle("Profiles"));
                    lastTitle = "Profiles";
                }

                _page.Children.Add(ProfileRow(profile, [.. _config.Profiles.Select(p => p.Id)]));
                var id = profile.Id;
                _jumps.Add(() => GoTo("profiles", id, null));
                continue;
            }

            var settings = ShownSettings.Where(s => s.ProfileOverridable && SettingsCatalog.MatchesSearch(s, rest)).ToList();
            if (settings.Count == 0)
            {
                continue;
            }

            _page.Children.Add(GroupTitle(where));
            lastTitle = where;
            foreach (var setting in settings)
            {
                var card = AddSettingCard(setting, profile.Id);
                var id = profile.Id;
                AddGoTo(card, $"Show in {profile.Name}", () => GoTo("profiles", id, setting.Key));
            }
        }

        // Key bindings.
        var lines = KeyBindingEditor.Lines(_config);
        var keyHits = KeyActions()
            .Select(a => (Action: a, Title: Actions.Title(a, PaneTabs),
                Variant: a.Action == TerminalAction.NewTab ? Actions.NewTabVariant(_config.Global) : "",
                Chords: _config.Keybindings.All.Where(b => b.Action == a).Select(b => b.Chord).ToList(),
                Sequences: _config.Keybindings.Sequences.Where(s => s.Action == a).Select(s => s.Keys).ToList()))
            .Where(k => All($"{k.Title} {k.Variant} {Actions.Format(k.Action)} {Actions.Category(k.Action)} {string.Join(' ', k.Chords)}", words))
            .Take(8)
            .ToList();
        if (keyHits.Count > 0)
        {
            _page.Children.Add(GroupTitle("Keyboard"));
            foreach (var hit in keyHits)
            {
                var label = hit.Variant.Length == 0 ? hit.Title : $"{hit.Title} ({hit.Variant})";
                var row = KeyRow(hit.Action, label, hit.Chords, hit.Sequences, lines);
                _page.Children.Add(row);
                var title = hit.Title;
                AddGoTo(row, "Show in Keyboard", () => GoTo("keyboard", null, null, keyFilter: title));
            }
        }

        if (_page.Children.Count <= 2)
        {
            _page.Children.Add(Note($"Nothing matches \"{query}\"."));
        }
    }

    /// <summary>Adds <paramref name="setting"/>'s card to the page and returns it.</summary>
    private Border AddSettingCard(SettingDef setting, string? profile)
    {
        var card = profile != null ? ProfileSettingCard(setting, profile, grouped: false)
            : setting.Kind == SettingKind.Scheme ? SchemeCard(setting, null)
            : setting.Kind == SettingKind.Files ? ShaderFilesCard(setting, null)
            : Card(setting);
        _page.Children.Add(card);
        return card;
    }

    /// <summary>A "Show in …" link under a result card's text, and the same jump for Enter.</summary>
    private void AddGoTo(Border card, string label, Action go)
    {
        _jumps.Add(go);
        var text = card.Child switch
        {
            Grid { Children: [StackPanel t, ..] } => t, // a setting's card
            StackPanel { Children: [Grid { Children: [StackPanel t, ..] }, ..] } => t, // a fold with a title of its own
            StackPanel { Children: [Grid { Children: [Grid { Children: [StackPanel t, ..] }, ..] }, ..] } => t, // a fold headed by a card (Pane style)
            StackPanel { Children: [TextBlock, ..] } t => t, // a card that's one column, like Environment variables
            _ => null,
        };
        if (text != null)
        {
            var link = new HyperlinkButton { Content = label, FontSize = 12, Padding = new Thickness(0, 2, 0, 0) };
            link.Click += (_, _) => go();
            text.Children.Add(link);
        }
    }

    /// <summary>Marks <paramref name="section"/> in the sidebar (or no section when null), without navigating.</summary>
    private void SelectSection(string? section)
    {
        _navigating = true;
        try
        {
            _nav.SelectedItem = section == null ? null
                : _nav.MenuItems.Concat(_nav.FooterMenuItems).OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == section);
        }
        finally
        {
            _navigating = false;
        }
    }

    /// <summary>
    /// Shows <paramref name="section"/> (a profile's page, or the keyboard page filtered), then
    /// brings setting <paramref name="key"/>'s card into view, focuses it and flashes it.
    /// </summary>
    private void GoTo(string section, string? profile, string? key, string? keyFilter = null)
    {
        _navigating = true;
        try
        {
            _search.Text = "";
            _section = section;
            _editing = profile;
            if (_editingShaders || _editingSchemes)
            {
                _editingShaders = _editingSchemes = false;
                PreviewForLibrary(open: false);
            }

            if (keyFilter != null)
            {
                _keyFilter = keyFilter;
            }

            _nav.SelectedItem = _nav.MenuItems.Concat(_nav.FooterMenuItems).OfType<NavigationViewItem>().First(i => (string)i.Tag == section);
        }
        finally
        {
            _navigating = false;
        }

        Render();
        _scroller.ChangeView(null, 0, null, disableAnimation: true);
        DispatcherQueue.SafeEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (key != null && _cards.TryGetValue((profile, key), out var found))
            {
                Reveal(found.Card, found.Control);
            }
            else if (keyFilter != null && _keyRows.Children.OfType<Border>().FirstOrDefault() is { } row)
            {
                Reveal(row, row);
            }
        });
    }

    private void Reveal(Border card, FrameworkElement control)
    {
        if (_foldOf.TryGetValue(card, out var open))
        {
            open();
            card.UpdateLayout();
        }

        card.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3, AnimationDesired = true });
        var target = control as Control ?? Microsoft.UI.Xaml.Input.FocusManager.FindFirstFocusableElement(control) as Control;
        target?.Focus(FocusState.Keyboard);
        Flash(card);
    }

    /// <summary>An accent border that holds for a moment and fades back (padding shrinks as the border grows, so nothing moves).</summary>
    private static void Flash(Border card)
    {
        var accent = ((SolidColorBrush)Application.Current.Resources["AccentFillColorDefaultBrush"]).Color;
        var (border, padding, thickness) = (card.BorderBrush, card.Padding, card.BorderThickness);
        var end = border is SolidColorBrush b ? b.Color : Color.FromArgb(0, accent.R, accent.G, accent.B);
        var brush = new SolidColorBrush(accent);
        card.BorderBrush = brush;
        card.BorderThickness = new Thickness(2);
        card.Padding = new Thickness(
            Math.Max(0, padding.Left - (2 - thickness.Left)), Math.Max(0, padding.Top - (2 - thickness.Top)),
            Math.Max(0, padding.Right - (2 - thickness.Right)), Math.Max(0, padding.Bottom - (2 - thickness.Bottom)));
        var fade = new ColorAnimation
        {
            From = accent,
            To = end,
            BeginTime = TimeSpan.FromMilliseconds(700),
            Duration = TimeSpan.FromMilliseconds(900),
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(fade, brush);
        Storyboard.SetTargetProperty(fade, "Color");
        var story = new Storyboard { Children = { fade } };
        story.Completed += (_, _) =>
        {
            card.BorderBrush = border;
            card.BorderThickness = thickness;
            card.Padding = padding;
        };
        story.Begin();
    }

    /// <summary>
    /// A profile setting's description, which says where its inherited value is set, as a link there
    /// ("Inherited from Appearance, where it's 11 pt."), or that the profile changed it ("Changed here. In Appearance, it's 11 pt.").
    /// </summary>
    private void InheritedText(TextBlock block, SettingDef setting, string inherited, bool own) =>
        InheritedText(block, setting, own, $", where it's {inherited}.", $", it's {inherited}.");

    /// <summary>
    /// The same for the inherited shader list: "Inherited from Appearance, which uses crt and bloom." or "Changed here.
    /// In Appearance, it uses no shaders."
    /// </summary>
    private void InheritedText(TextBlock block, SettingDef setting, IReadOnlyList<string> shaders, bool own)
    {
        var uses = shaders.Count == 0 ? "no shaders" : JoinAnd(shaders);
        InheritedText(block, setting, own, $", which uses {uses}.", $", it uses {uses}.");
    }

    /// <summary>The words after the link: <paramref name="inheritedEnd"/> while inherited, <paramref name="changedEnd"/> once changed.</summary>
    private void InheritedText(TextBlock block, SettingDef setting, bool own, string inheritedEnd, string changedEnd)
    {
        var section = setting.Section;
        var link = new Hyperlink();
        link.Inlines.Add(new Run { Text = SectionTitle(section) });
        link.Click += (_, _) => GoTo(section, null, setting.Key);
        block.Inlines.Clear();
        block.Inlines.Add(new Run { Text = own ? "Changed here. In " : "Inherited from " });
        block.Inlines.Add(link);
        block.Inlines.Add(new Run { Text = own ? changedEnd : inheritedEnd });
        block.Visibility = Visibility.Visible;
    }
}
