using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;

namespace Zinc;

// Config reloads: a window takes the new settings in place, and shows what's wrong with the file.
public sealed partial class MainWindow
{
    private void SetUpConfigNotice()
    {
        OpenConfigButton.Click += (_, _) => OpenConfigFile();
        ShowConfigProblems(_config, applied: true);
    }

    private void OpenConfigFile()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_config.Path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            // No app for .toml files, so fall back to Notepad.
            Log.Write($"config: open with the default app failed ({ex.Message}); using notepad");
            Process.Start("notepad.exe", $"\"{_config.Path}\"");
        }
    }

    private (WindowBackdrop, double, Windows.UI.Color)? _backdrop;

    /// <summary>
    /// The window's glass (<c>[window] backdrop</c>, <c>backdrop-tint</c>), tinted with the terminal's
    /// background. It's set again only when one of them changes, because each set restarts it.
    /// </summary>
    private void ApplyBackdrop()
    {
        var tint = Zinc.Terminal.TerminalRenderer.ToColor(_config.Global.BackdropColor ?? _config.Global.Theme.Background);
        var wanted = (_config.Global.Backdrop, _config.Global.BackdropTint, tint);
        if (TestHooks.Deterministic || _backdrop == wanted)
        {
            return;
        }

        _backdrop = wanted;
        if (_quick)
        {
            // See-through and untinted, because the quick terminal fades and grows in, and a backdrop (or a tint)
            // would sit there at full size meanwhile. The terminal draws its own background.
            SystemBackdrop = new ClearBackdrop(Windows.UI.Color.FromArgb(0, 0, 0, 0));
            return;
        }

        SystemBackdrop = _config.Global.Backdrop switch
        {
            WindowBackdrop.Acrylic => new GlassBackdrop(tint, _config.Global.BackdropTint),
            WindowBackdrop.None => new ClearBackdrop(Windows.UI.Color.FromArgb((byte)(255 * _config.Global.BackdropTint), tint.R, tint.G, tint.B)),
            _ => new Microsoft.UI.Xaml.Media.MicaBackdrop(),
        };
    }

    /// <summary>
    /// The line between split panes, from <c>divider-color</c> or else Zinc's gray. Every divider shares the brush.
    /// </summary>
    private void ApplyDividerColor() =>
        _dividerBrush.Color = _config.Global.DividerColor is { } color ? Zinc.Terminal.TerminalRenderer.ToColor(color) : DefaultDividerColor;

    /// <summary>
    /// Takes new settings without restarting anything. Every tab re-resolves its profile by id and updates its colors,
    /// font and padding, and the strips, dimming and menus update with them. Where the workspace tabs sit (top or left)
    /// applies to windows opened from now on.
    /// </summary>
    internal void ApplyConfig(ConfigFile config)
    {
        _config = config;
        ForgetShaderProblems(); // the terminals report them again, as they are now
        ApplyDividerColor();
        ApplyBackdrop();
        foreach (var tab in AllTabs())
        {
            foreach (var pane in tab.Workspace.Tabs)
            {
                // A profile no longer in the file keeps the settings it had.
                if (config.FindProfile(pane.Profile.Id) is { } profile)
                {
                    pane.Profile = profile;
                }

                // Its own color scheme, if it has one, over the profile's.
                if (pane.ColorScheme is { } scheme && config.Themes.Apply(pane.Profile.Config, scheme) is { } themed)
                {
                    pane.Profile = pane.Profile with { Config = themed };
                }

                pane.Control.ApplyConfig(pane.Profile.Config);
            }

            UpdateFocusBorders(tab);
            UpdateTitle(tab);
            ApplyTabBackground(tab, force: true);

            // Its menu shows shortcuts, which may have changed.
            tab.Item.ContextFlyout = BuildTabMenu(tab);
            if (_workspaceList?.ElementFor(tab) is { } listItem)
            {
                listItem.ContextFlyout = tab.Item.ContextFlyout;
            }
        }

        RefreshWorkspaceList();
        BuildNewTabMenu();
        UpdateCommandCenter(); // the palette's shortcut may have changed
        ApplyChromeConfig(config.Global);
        ShowConfigProblems(config, applied: true);
    }

    /// <summary>
    /// Shows the file's problems, if any. When <paramref name="applied"/> is false, the file isn't
    /// valid TOML (likely saved mid-edit), so the settings in force stay until it is.
    /// </summary>
    internal void ShowConfigProblems(ConfigFile config, bool applied)
    {
        if (config.Warnings.Count == 0)
        {
            ConfigNotice.IsOpen = false;
            return;
        }

        ConfigNotice.Severity = config.HasErrors ? InfoBarSeverity.Error : InfoBarSeverity.Warning;
        ConfigNotice.Title = !applied ? "Couldn't reload settings"
            : config.HasErrors ? "Couldn't load all settings"
            : "Some settings were ignored";
        const int shown = 4;
        var lines = config.Warnings.Take(shown).ToList();
        if (config.Warnings.Count > shown)
        {
            var more = config.Warnings.Count - shown;
            lines.Add(more == 1 ? "And 1 more problem." : $"And {more} more problems.");
        }

        if (!applied)
        {
            lines.Insert(0, "Zinc is still using your previous settings. Fix the error and save the file to try again.");
        }
        else if (config.HasErrors)
        {
            lines.Insert(0, "Fix the error and save the file to try again.");
        }

        ConfigNotice.Message = string.Join("\n", lines);
        ConfigNotice.IsOpen = true;
    }
}
