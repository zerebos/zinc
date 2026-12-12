using System.Text.RegularExpressions;

namespace Zinc.Tests;

/// <summary>
/// A handler on a window's own event, or on a timer's <c>Tick</c>, keeps what it refers to alive for good, which is
/// usually the window. Nothing fails when that happens, so this test reads the app's source for those subscriptions.
/// The test reads text, so it knows a window only by the type its variable is declared with, and it misses a window
/// reached another way (through a property, say).
/// </summary>
public class WindowHandlerTests
{
    /// <summary>The window events that keep their handlers for good. The events of a window's <c>AppWindow</c> don't.</summary>
    private const string WindowEvents = "Closed|Activated|SizeChanged|VisibilityChanged";

    /// <summary>The subscriptions that are safe as they are, by file and the line's text, each with the reason.</summary>
    private static readonly Dictionary<(string File, string Line), string> Allowed = new()
    {
        [("Ui.cs", "window.Closed += handler;")] = "OnClosed itself, whose handler removes itself",
        [("Ui.cs", "timer.Tick += (sender, _) =>")] = "OnTick itself, which holds the tick weakly",
        [("MainWindow.xaml.cs", "Activated += OnActivated;")] = "the window's close handler removes it",
        [("SettingsWindow.cs", "Activated += OnActivated;")] = "the window's close handler removes it",
        [("WindowCloak.cs", "window.VisibilityChanged += (_, args) =>")] = "refers to the cloak, which doesn't hold the window",
        [("Terminal/TerminalControl.cs", "_blinkTimer.Tick += OnBlink;")] = "the pane's Close removes it",
    };

    [Fact]
    public void NoHandlerIsLeftOnAWindowOrATimer()
    {
        var root = Path.Combine(OpenSourceNoticesTests.Root, "src", "Zinc");
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Name: Path.GetRelativePath(root, path).Replace('\\', '/'), Path: path))
            .Where(f => !f.Name.StartsWith("bin/", StringComparison.Ordinal) && !f.Name.StartsWith("obj/", StringComparison.Ordinal))
            .ToDictionary(f => f.Name, f => File.ReadAllLines(f.Path));
        var source = string.Join('\n', files.Values.SelectMany(lines => lines));

        // The window classes, and every field, local, and parameter declared as one of them or set to a new one.
        var classes = Regex.Matches(source, @"\bclass\s+(\w+)[^{\n]*:\s*Window\b").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.Contains("MainWindow", classes);
        var types = string.Join('|', classes.Append("Window"));
        var windows = Regex.Matches(source, $@"\b(?:{types})\??\s+(_?[a-z]\w*)").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(source, $@"((?:\w+\s*=\s*)+)new\s+(?:{types})\b")
                .SelectMany(m => m.Groups[1].Value.Split('=', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
            .ToHashSet();

        var subscription = new Regex($@"(?<![\w.])(?:(?<on>[\w.]+)\.)?(?<event>{WindowEvents}|Tick)\s*\+=");
        var found = new List<string>();
        var used = new HashSet<(string, string)>();
        foreach (var (name, lines) in files)
        {
            // A subscription with nothing or `this` in front of it is on the class itself, which is a window when the
            // file belongs to a window class.
            var inWindow = classes.Any(c => Path.GetFileName(name).StartsWith(c + ".", StringComparison.Ordinal));
            for (var i = 0; i < lines.Length; i++)
            {
                if (subscription.Match(lines[i]) is not { Success: true } match)
                {
                    continue;
                }

                var on = match.Groups["on"].Value;
                var onWindow = on is "" or "this" ? inWindow : windows.Contains(on.Split('.')[^1]);
                if (match.Groups["event"].Value != "Tick" && !onWindow)
                {
                    continue; // an element's event, which XAML frees with the element
                }

                var key = (name, lines[i].Trim());
                if (Allowed.ContainsKey(key))
                {
                    used.Add(key);
                }
                else
                {
                    found.Add($"{name}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(found.Count == 0, "A handler here stays on its window or timer for good, and keeps what it refers to alive. " +
            "Use OnClosed or OnTick (Ui.cs), or remove the handler when the window closes and add the line to Allowed:\n" + string.Join('\n', found));
        var unused = Allowed.Keys.Where(key => !used.Contains(key)).Select(key => $"{key.File}: {key.Line}").ToList();
        Assert.True(unused.Count == 0, "Allowed names lines that are gone:\n" + string.Join('\n', unused));
    }
}
