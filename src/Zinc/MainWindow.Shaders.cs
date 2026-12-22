using Microsoft.UI.Xaml.Controls;
using Zinc.Shaders;
using Zinc.Terminal;

namespace Zinc;

// Custom shaders that couldn't be used get one notice for the window, whichever terminals report them.
public sealed partial class MainWindow
{
    // Each terminal's problems as of its last load (most share the same lines, because they use the same shaders).
    private readonly Dictionary<TerminalControl, IReadOnlyList<ShaderProblem>> _shaderProblems = [];
    private readonly HashSet<ShaderProblem> _dismissedShaderProblems = [];
    private bool _shaderNoticeWired;

    /// <summary>
    /// A terminal loaded its shaders. The notice shows every terminal's problems, and closes once none are left (a fixed
    /// file takes its line back). A problem the notice was closed on stays quiet until the next config reload.
    /// </summary>
    private void ShowShaderProblems(TerminalControl control, IReadOnlyList<ShaderProblem> problems)
    {
        if (!_shaderNoticeWired)
        {
            _shaderNoticeWired = true;
            ShaderNotice.CloseButtonClick += (_, _) => _dismissedShaderProblems.UnionWith(_shaderProblems.Values.SelectMany(p => p));
        }

        _shaderProblems[control] = problems;
        UpdateShaderNotice();
    }

    /// <summary>A terminal left the window (closed or moved), so its problems go with it.</summary>
    private void ForgetShaderProblems(TerminalControl control)
    {
        if (_shaderProblems.Remove(control))
        {
            UpdateShaderNotice();
        }
    }

    /// <summary>
    /// On a config reload the terminals load their shaders again, so problems the notice was closed on may show again.
    /// </summary>
    private void ForgetShaderProblems() => _dismissedShaderProblems.Clear();

    private void UpdateShaderNotice()
    {
        var lines = _shaderProblems.Values.SelectMany(p => p).Distinct().Where(p => !_dismissedShaderProblems.Contains(p)).ToList();
        if (lines.Count == 0)
        {
            ShaderNotice.IsOpen = false;
            return;
        }

        var single = lines.Count == 1 ? lines[0] : null;
        ShaderNotice.Title = single == ShaderProblem.DrawingDisabled || single == ShaderProblem.NeedsNewTerminal
            ? "Custom shaders aren't running"
            : single?.SourceFile is { } source
            ? $"Couldn't compile {Path.GetFileName(source)}"
            : single != null ? "Couldn't load a shader" : "Couldn't load these shaders";
        ShaderNotice.Message = single?.Detail ?? string.Join("\n", lines.Select(p => p.Message));
        ShaderActionButton.Flyout = null;
        ShaderActionButton.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
        if (single == ShaderProblem.NeedsNewTerminal)
        {
            ShaderActionButton.Command = null;
            ShaderActionButton.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        }
        else if (single == ShaderProblem.DrawingDisabled)
        {
            ShaderActionButton.Content = "Open Advanced settings";
            ShaderActionButton.Command = Run(() => App.Instance.ShowSettings("advanced"));
        }
        else if (single?.SourceFile is { } file)
        {
            ShaderActionButton.Content = "Open shader";
            ShaderActionButton.Command = Run(() => SettingsWindow.OpenShader(file));
        }
        else if (lines.Any(p => p.SourceFile != null))
        {
            var menu = new MenuFlyout();
            foreach (var path in lines.Select(p => p.SourceFile).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                menu.Items.Add(new MenuFlyoutItem { Text = path, Command = Run(() => SettingsWindow.OpenShader(path)) });
            }
            menu.Items.Add(new MenuFlyoutItem { Text = "Open config", Command = Run(OpenConfigFile) });
            ShaderActionButton.Content = "Open file…";
            ShaderActionButton.Command = null;
            ShaderActionButton.Flyout = menu;
        }
        else
        {
            ShaderActionButton.Content = "Open config";
            ShaderActionButton.Command = Run(OpenConfigFile);
        }
        ShaderNotice.IsOpen = true;
    }
}
