using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Zinc.Pty;

namespace Zinc;

/// <summary>
/// "Default terminal app" is not a config.toml setting but Windows' own (Windows Settings can change it
/// too), so the switch shows and changes Windows' state (<see cref="DefaultTerminal"/>).
/// </summary>
internal sealed partial class SettingsWindow
{
    /// <summary>
    /// Reads Windows' default terminal again and updates the card. Null while the page doesn't show the card.
    /// Windows Settings can change the default while this window is open, so the window calls this whenever it
    /// comes to the front.
    /// </summary>
    private Action? _refreshDefaultTerminal;

    private void DefaultTerminalCard()
    {
        var dt = DefaultTerminal.ForUser();
        DefaultTerminal.State? Read()
        {
            try
            {
                return dt.Current();
            }
            catch (Exception ex)
            {
                Log.Write($"default terminal: couldn't read Windows' setting: {ex.Message}");
                return null;
            }
        }

        if (Read() is not { } state)
        {
            return;
        }

        var (panel, toggle) = Switch("Default terminal app");
        var (text, detail) = RowText("Default terminal app", "");
        var open = new Button { Content = "Open Windows Settings" };
        open.Click += (_, _) => Process.Start(new ProcessStartInfo("ms-settings:developers") { UseShellExecute = true });

        void Show(DefaultTerminal.State state)
        {
            var noHost = state == DefaultTerminal.State.NoConsoleHost;
            detail.Text = noHost
                ? "In Windows Settings, choose Windows Terminal as the default terminal app first. Its Preview and Canary versions work too. Zinc then takes over from the one you chose."
                : "Programs that open a console outside a terminal (a script you double-click, Run, an installer) open in a Zinc tab.";
            open.Visibility = noHost ? Visibility.Visible : Visibility.Collapsed;
            toggle.IsEnabled = !noHost;
            toggle.IsOn = state == DefaultTerminal.State.Zinc; // this runs the toggle's handler, which changes nothing when the value matches Windows
        }

        Show(state);
        toggle.Toggled += (_, _) =>
        {
            try
            {
                if (toggle.IsOn && dt.Current() != DefaultTerminal.State.Zinc && Environment.ProcessPath is { } exe)
                {
                    var done = dt.Enable(exe);
                    Log.Write($"default terminal: {(done ? "Zinc is the default terminal" : "no console host to keep")}");
                }
                else if (!toggle.IsOn && dt.Current() == DefaultTerminal.State.Zinc)
                {
                    dt.Disable();
                    Log.Write("default terminal: given back");
                }
            }
            catch (Exception ex)
            {
                Log.Write($"default terminal: couldn't change Windows' setting: {ex.Message}");
            }

            toggle.IsOn = dt.Current() == DefaultTerminal.State.Zinc; // what Windows has now
        };

        _refreshDefaultTerminal = () =>
        {
            if (Read() is { } now)
            {
                Show(now);
            }
        };

        var control = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { open, panel } };
        _page.Children.Add(CardBorder(TextAndControl(text, control)));
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            _refreshDefaultTerminal?.Invoke();
        }
    }
}
