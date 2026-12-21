namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the Notifications section, in the order the window shows them.</summary>
    private static SettingDef[] NotificationSettings() =>
    [
        new("notifications", "Long commands", "notify.command-finished", "When a command finishes",
            "Applies to long commands that finish in an unfocused tab. Requires shell integration.", SettingKind.Choice)
            { Choices = NotifyChoices, Binding = Bind.Enum<NotifyMode>((c, v) => c with { NotifyCommandFinished = v }) },
        new("notifications", "Long commands", "notify.command-finished-after", "Minimum command duration",
            "Enter a time in seconds or include a unit (like `45s` or `2m`). Set to 0 to include short commands too.", SettingKind.Text)
            {
                Placeholder = "10", NumbersAsNumbers = true,
                Binding = Bind.Custom(
                    (c, v) => Bind.AsText(v) is { } s && Config.TryDuration(s, out var d)
                        ? c with { NotifyCommandFinishedAfter = d }
                        : null,
                    [Accepts.Number(0, null), Accepts.Text()],
                    c => Bind.Tidy(c.NotifyCommandFinishedAfter.TotalSeconds)),
            },
        new("notifications", "Long commands", "notify.command-finished-sound", "Command completion sound",
            "Plays with the tab dot. If a Windows notification appears, its sound plays instead.", SettingKind.Choice)
            {
                Choices = [new("None", "off"), new("Windows notification sound", "notification"), new("Windows default beep", "beep")],
                Binding = Bind.Enum<FinishedSound>((c, v) => c with { CommandFinishedSound = v }),
            },
        new("notifications", "Programs", "notify.programs", "Program notifications",
            "Applies to notifications from programs using OSC 9 or OSC 777. Zinc ignores requests from the focused tab.", SettingKind.Choice)
            { Choices = NotifyChoices, Binding = Bind.Enum<NotifyMode>((c, v) => c with { NotifyPrograms = v }) },
        new("notifications", "Dot colors", "notify.finished-color", "Finished",
            "Also used for program notifications.", SettingKind.Color)
            {
                NullLabel = "Use Zinc's green", Placeholder = "Zinc's green",
                Binding = Bind.Color((c, v) => c with { DotFinishedColor = v }),
            },
        new("notifications", "Dot colors", "notify.bell-color", "Bell", "", SettingKind.Color)
            {
                NullLabel = "Use Zinc's amber", Placeholder = "Zinc's amber",
                Binding = Bind.Color((c, v) => c with { DotBellColor = v }),
            },
        new("notifications", "Dot colors", "notify.failed-color", "Failed", "Also used when a program exits with an error.", SettingKind.Color)
            {
                NullLabel = "Use Zinc's red", Placeholder = "Zinc's red",
                Binding = Bind.Color((c, v) => c with { DotFailedColor = v }),
            },
    ];

    // A property, not a field, because a field in another partial file could be read before it's set.
    private static SettingChoice[] NotifyChoices =>
    [
        new("Tab dot", "badge", "Shows a dot on the tab. The taskbar button also flashes if another window is active."),
        new("When another window is active", "toast", "Shows a dot on the tab. You only get a Windows notification if you're working in a different window."),
        new("Always notify", "toast-always", "Shows a dot and a Windows notification even if you're working in another tab or pane in the same window."),
        new("None", "never"),
    ];
}
