namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the Advanced section, in the order the window shows them.</summary>
    private static SettingDef[] AdvancedSettings() =>
    [
        new("advanced", "Command line", "cli.remote-control", "Remote control",
            "Any program running under your account can use `zn` to open, arrange, and close tabs, read their contents, and send keystrokes.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.RemoteControl, (c, v) => c with { RemoteControl = v }) },
        new("advanced", "Command line", "cli.path", "Use zn in other terminals",
            "Adds `zn` to your PATH for new shells. Shells opened in Zinc already have it.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.ZnOnPath, (c, v) => c with { ZnOnPath = v }) },
        new("advanced", "Rendering", "window.low-latency-drawing", "Low-latency drawing",
            "Shows typed characters about one frame sooner. Turn this off if text looks wrong or stops updating. Applies to new terminals.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.LowLatencyDrawing, (c, v) => c with { LowLatencyDrawing = v }) },
        new("advanced", "Rendering", "window.free-hidden-memory", "Free graphics memory when hidden",
            "Applies to hidden tabs, minimized windows, and the hidden quick terminal. Turn this off if switching tabs causes a flash. Requires \"Low-latency drawing\".",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.FreeHiddenMemory, (c, v) => c with { FreeHiddenMemory = v }) },
        new("advanced", "Rendering", "window.free-hidden-after", "Free memory after",
            "Enter a delay in seconds or include a unit (like `45s` or `2m`).", SettingKind.Text)
            {
                Placeholder = "60", NumbersAsNumbers = true,
                Binding = Bind.Custom(
                    (c, v) => Bind.AsText(v) is { } s && Config.TryDuration(s, out var d) && d >= TimeSpan.FromSeconds(1)
                        ? c with { FreeHiddenAfter = d }
                        : null,
                    [Accepts.Number(1, null), Accepts.Text()],
                    c => Bind.Tidy(c.FreeHiddenAfter.TotalSeconds)),
            },
        new("advanced", "Rendering", "window.software-rendering", "Software rendering",
            "Uses the CPU instead of the GPU. This can be slower, but may fix display issues in virtual machines or over Remote Desktop. Applies to new terminals.",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.SoftwareRendering, (c, v) => c with { SoftwareRendering = v }) },
        new("advanced", "Troubleshooting", "debug.logging", "Debug log",
            "For a bug report, turn this on, reproduce the problem, then choose \"Copy log\".",
            SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.Logging, (c, v) => c with { Logging = v }) },
    ];
}
