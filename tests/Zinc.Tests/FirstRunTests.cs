using Zinc.Settings;

namespace Zinc.Tests;

public class FirstRunTests
{
    private static ConfigFile Read(string text) => ConfigFile.Parse(text);

    [Fact]
    public void ANewConfigNamesTheSchemaFirstAndReadsCleanly()
    {
        Assert.StartsWith("#:schema " + ConfigSchema.Url + "\n", FirstRun.Template);
        Assert.Empty(Read(FirstRun.Template).Warnings);

        // Choices written into it keep the schema line first.
        var text = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Top, "Dracula", "Cascadia Mono", "cmd"));
        Assert.StartsWith("#:schema ", text);
    }

    [Fact]
    public void WorkspacesInTheSidebarWithTheirOwnSchemeFontAndShell()
    {
        var text = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, "Dracula", "JetBrainsMono NF", "wsl:Fedora"));
        Assert.StartsWith(FirstRun.Template, text);
        var config = ConfigFile.Parse(text, "config.toml", bundledThemes: Path.GetTempPath());
        Assert.Equal(WorkspaceTabs.Left, config.Global.WorkspaceTabs);
        Assert.True(config.Global.PaneTabs);
        Assert.Equal("JetBrainsMono NF", config.Global.FontFamily);
        Assert.Contains("theme = \"Dracula\"", text);
        Assert.Contains("default-profile = \"wsl:Fedora\"", text);
        // A top-level key must come before any table to stay top-level.
        Assert.True(text.IndexOf("default-profile", StringComparison.Ordinal) < text.IndexOf('[', StringComparison.Ordinal));
        // Read as the top-level setting (tests don't discover profiles, so it names none here).
        Assert.Contains(config.Warnings, w => w.Contains("\"default-profile\" is \"wsl:Fedora\", which isn't a profile"));
    }

    [Fact]
    public void SimpleIsTabsOnTopWithoutGroups()
    {
        var config = Read(FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Left, null, null, null)));
        Assert.Equal(WorkspaceTabs.Top, config.Global.WorkspaceTabs); // "on the left" only applies to workspaces
        Assert.False(config.Global.PaneTabs);
    }

    [Fact]
    public void TheOldNameForPaneTabsGoes()
    {
        // The file keeps one name for it, as when the settings window writes it (SettingsWriter).
        const string existing = "[window]\ntab-groups = true\n";
        var text = FirstRun.Apply(existing, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Top, null, null, null), Read(existing));
        Assert.DoesNotContain("tab-groups", text);
        Assert.False(Read(text).Global.PaneTabs);
    }

    [Fact]
    public void KnowsTheSchemeTheConfigNames()
    {
        // So the page, reopened, starts on it (and saving doesn't drop it).
        Assert.Equal("Dracula", Read("[colors]\ntheme = \"Dracula\"").SchemeName);
        Assert.Null(Read("[font]\nsize = 12").SchemeName);
        Assert.Null(Read("[profile.x]\ncolors.theme = \"Dracula\"").SchemeName); // a profile's own isn't the default
    }

    [Fact]
    public void SavingItUntouchedLeavesTheFileAlone()
    {
        const string existing = "[colors]\ntheme = \"Dracula\"\n\n[window]\nworkspace-tabs = \"left\"\n";
        var current = Read(existing);
        var same = new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, "Dracula", null, current.DefaultProfile.Id);
        Assert.Equal(existing, FirstRun.Apply(existing, same, current));
    }

    [Fact]
    public void ReopenedLaterItKeepsTheRestOfTheFile()
    {
        const string existing = "# mine\n[font]\nfamily = \"Iosevka\"\nsize = 12  # just right\n\n[colors]\ntheme = \"0x96f\"\n";
        var text = FirstRun.Apply(existing, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Top, "Dracula", null, null));
        Assert.Contains("# mine", text);
        Assert.Contains("size = 12  # just right", text);
        Assert.Contains("theme = \"Dracula\"", text);
        Assert.DoesNotContain("Iosevka", text); // back to the default font
        Assert.DoesNotContain("default-profile", text); // not chosen, so not written
    }

    [Fact]
    public void ALightDarkPairIsWrittenAsTheScheme()
    {
        var text = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Top, "light:Catppuccin Latte,dark:Catppuccin Mocha", null, null));
        Assert.Contains("theme = \"light:Catppuccin Latte,dark:Catppuccin Mocha\"", text);
    }

    [Fact]
    public void ChoosingZincsOwnPairRemovesAWrittenScheme()
    {
        // The welcome window hands back null for Zinc's own pair, which is the default.
        const string existing = "[colors]\ntheme = \"light:Lit Cell Light,dark:Lit Cell\"\n";
        var text = FirstRun.Apply(existing, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Top, null, null, null), Read(existing));
        Assert.DoesNotContain("theme", text);
    }

    [Fact]
    public void NotificationsAreWrittenOnlyWhenAskedFor()
    {
        var toast = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Top, null, null, null, ToastWhenDone: true));
        Assert.Contains("command-finished = \"toast\"", toast);
        var dot = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Top, null, null, null, ToastWhenDone: false));
        Assert.DoesNotContain("command-finished", dot);

        Assert.False(FirstRun.ToastFor(Read(dot).Global.NotifyCommandFinished));
        Assert.True(FirstRun.ToastFor(Read(toast).Global.NotifyCommandFinished));
    }

    [Theory]
    [InlineData("never", NotifyMode.Never)]
    [InlineData("toast-always", NotifyMode.ToastAlways)]
    public void ReopeningWelcomePreservesCustomChoicesUntilReplaced(string mode, NotifyMode expected)
    {
        var text = "[window]\nworkspace-tabs = \"left\"\npane-tabs = false\n" +
            $"[notify]\ncommand-finished = \"{mode}\"\ncommand-finished-after = \"2m\"\n";
        var current = Read(text);
        var config = current.Global;
        var choices = new WelcomeChoices(FirstRun.StyleFor(config), config.WorkspaceTabs, null, null,
            current.DefaultProfile.Id, FirstRun.ToastFor(config.NotifyCommandFinished));
        Assert.Null(choices.Style);
        Assert.Null(choices.ToastWhenDone);
        Assert.Equal(text, FirstRun.Apply(text, choices, current));

        Config Save(WelcomeChoices changed) => Read(FirstRun.Apply(text, changed, current)).Global;
        var recolored = Save(choices with { Scheme = "Dracula" });
        Assert.Equal(WorkspaceTabs.Left, recolored.WorkspaceTabs);
        Assert.False(recolored.PaneTabs);
        Assert.Equal(expected, recolored.NotifyCommandFinished);
        Assert.Equal(TimeSpan.FromMinutes(2), recolored.NotifyCommandFinishedAfter);

        Assert.Equal(NotifyMode.Toast, Save(choices with { ToastWhenDone = true }).NotifyCommandFinished);
        Assert.Equal(NotifyMode.Badge, Save(choices with { ToastWhenDone = false }).NotifyCommandFinished);
        Assert.Equal(WorkStyle.Workspaces, FirstRun.StyleFor(Save(choices with { Style = WorkStyle.Workspaces })));
        Assert.Equal(WorkStyle.Simple, FirstRun.StyleFor(Save(choices with { Style = WorkStyle.Simple })));
    }

    [Theory]
    [InlineData("Catppuccin Mocha", "Catppuccin Latte")]
    [InlineData("Solarized Dark", "Solarized Light")]
    [InlineData("Tokyo Night", "Tokyo Night Day")]
    [InlineData("Rose Pine", "Rose Pine Dawn")]
    [InlineData("Dracula", "Catppuccin Latte")] // no counterpart, so a well-known light scheme
    [InlineData("Lit Cell", "Lit Cell Light")]
    [InlineData(null, "Lit Cell Light")] // Zinc's own colors
    public void LightSchemesPairWithTheirDarkOnes(string? dark, string light)
    {
        string[] names = ["Catppuccin Latte", "Catppuccin Mocha", "Dracula", "Lit Cell", "Lit Cell Light", "Rose Pine", "Rose Pine Dawn",
            "Solarized Dark", "Solarized Light", "Tokyo Night", "Tokyo Night Day"];
        Assert.Equal(light, ThemeLibrary.LightCounterpart(dark, names));
    }

    [Fact]
    public void BundledLitCellIsZincsOwnColors()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Zinc.slnx")))
        {
            dir = dir.Parent;
        }

        var file = ThemeLibrary.ApplyFile(new Config { Theme = Zinc.Terminal.TerminalTheme.SchemeBase },
            Path.Combine(dir.FullName, "assets", "zinc-themes", "Lit Cell")).Theme;
        var own = Zinc.Terminal.TerminalTheme.Default;
        Assert.Equal((own.Background, own.Foreground, own.Cursor, own.CursorText, own.SelectionBackground, own.SelectionForeground),
            (file.Background, file.Foreground, file.Cursor, file.CursorText, file.SelectionBackground, file.SelectionForeground));
        Assert.Equal(own.Palette.OrderBy(p => p.Key), file.Palette.OrderBy(p => p.Key));
    }

    [Fact]
    public void CompactSetsTheFivePaneSettings()
    {
        var text = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, null, null, null, PaneStyle: PaneStyleKind.Compact));
        Assert.Equal(PaneStyleKind.Compact, PaneStyle.Of(Read(text).ValueOf));
    }

    [Fact]
    public void CardsRemovesThemAndNullLeavesAMixAlone()
    {
        const string existing = "[window]\npane-gap = 0\npane-focus = \"tab-accent\"\n";
        var current = Read(existing);
        var cards = FirstRun.Apply(existing, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, null, null, null, PaneStyle: PaneStyleKind.Cards), current);
        Assert.DoesNotContain("pane-gap", cards);
        Assert.DoesNotContain("pane-focus", cards);
        var mixed = FirstRun.Apply(existing, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, null, null, null), current);
        Assert.Contains("pane-gap = 0", mixed);
        Assert.Contains("pane-focus = \"tab-accent\"", mixed);
    }

    [Fact]
    public void AStyleAlreadyInForceIsntRewritten()
    {
        var compact = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, null, null, null, PaneStyle: PaneStyleKind.Compact));
        var current = Read(compact);
        var same = new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, null, null, current.DefaultProfile.Id, PaneStyle: PaneStyleKind.Compact);
        Assert.Equal(compact, FirstRun.Apply(compact, same, current));
    }

    [Fact]
    public void CardsUnderWorkspacesAlongTheTopShowsHeadersOnlyOnceSplit()
    {
        var sidebar = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Left, null, null, null, PaneStyle: PaneStyleKind.Cards));
        Assert.DoesNotContain("pane-headers", sidebar);
        Assert.Equal(PaneHeaders.Always, Read(sidebar).Global.PaneHeaders);

        foreach (var choices in new[]
        {
            new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Top, null, null, null, PaneStyle: PaneStyleKind.Cards),
            new WelcomeChoices(WorkStyle.Simple, WorkspaceTabs.Left, null, null, null, PaneStyle: PaneStyleKind.Cards), // Simple puts the workspaces along the top
        })
        {
            var top = FirstRun.Apply(null, choices);
            Assert.Equal(PaneHeaders.Auto, Read(top).Global.PaneHeaders);
            Assert.Equal(6, Read(top).Global.PaneGap);
        }

        var compact = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Top, null, null, null, PaneStyle: PaneStyleKind.Compact));
        Assert.Equal(PaneHeaders.WithTabs, Read(compact).Global.PaneHeaders);
    }

    [Fact]
    public void CardsAlongTheTopStillReadsAsCardsAndTheSidebarBringsTheHeadersBack()
    {
        var top = FirstRun.Apply(null, new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Top, null, null, null, PaneStyle: PaneStyleKind.Cards));
        var current = Read(top);
        Assert.Equal(PaneStyleKind.Cards, PaneStyle.Of(current.ValueOf));

        // Saving the same choices again leaves the file as it is.
        var same = new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Top, null, null, current.DefaultProfile.Id, PaneStyle: PaneStyleKind.Cards);
        Assert.Equal(top, FirstRun.Apply(top, same, current));

        var sidebar = FirstRun.Apply(top, same with { WorkspacesOn = WorkspaceTabs.Left }, current);
        Assert.DoesNotContain("pane-headers", sidebar);
        Assert.Equal(PaneHeaders.Always, Read(sidebar).Global.PaneHeaders);
    }

    [Fact]
    public void ASaveThatChangesNeitherTheStyleNorTheWorkspacesLeavesTheHeadersAlone()
    {
        const string existing = "[window]\nworkspace-tabs = \"top\"\n"; // Cards with a header on every pane, chosen in Settings
        var current = Read(existing);
        var same = new WelcomeChoices(WorkStyle.Workspaces, WorkspaceTabs.Top, null, null, current.DefaultProfile.Id, PaneStyle: PaneStyleKind.Cards);
        Assert.Equal(existing, FirstRun.Apply(existing, same, current));
    }
}
