using System.Globalization;

namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>The settings in the Appearance section, in the order the window shows them.</summary>
    private static SettingDef[] AppearanceSettings() =>
    [
        new("appearance", "Font", "font.family", "Font", "Any monospace font. Nerd Fonts also show prompt icons.", SettingKind.Font)
            { Binding = Bind.Text(c => c.FontFamily, (c, v) => c with { FontFamily = v }) },
        new("appearance", "Font", "font.size", "Size", "Ctrl+0 returns to this size.", SettingKind.Number)
            {
                Unit = "pt", Minimum = 4, Maximum = 72, Step = 0.5,
                Binding = Bind.Number(c => c.FontSize, (c, v) => c with { FontSize = (float)v }),
            },
        new("appearance", "Font", "font.weight", "Regular weight", "", SettingKind.Choice)
            {
                Choices = WeightChoices,
                Binding = Weight((c, w) => c with { FontWeight = w }),
            },
        new("appearance", "Font", "font.bold-weight", "Bold weight", "", SettingKind.Choice)
            {
                Choices = WeightChoices,
                Binding = Weight((c, w) => c with { BoldWeight = w }),
            },
        new("appearance", "Font", "font.ligatures", "Ligatures",
            "Combine characters like `=>` and `!=` into a single symbol when the font supports it. Move the cursor over the symbol to see the character underneath.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.FontLigatures, (c, v) => c with { FontLigatures = v }) },
        new("appearance", "Font", "font.fallback", "Fallback fonts",
            "For missing characters, Zinc tries these fonts in order before asking Windows to pick one. Separate font names with commas.",
            SettingKind.Text)
            {
                Placeholder = "Symbols Nerd Font, Noto Sans JP", PlaceholderIsExample = true, DefaultText = "None, so Windows picks",
                Binding = Bind.Custom((c, v) => Config.NormalizeFallback(v) is { } fonts ? c with { FontFallback = fonts } : null,
                    [Accepts.Text(), Accepts.List([Accepts.Text()])], c => c.FontFallback is { Length: > 0 } fonts ? fonts : null),
            },
        new("appearance", "Font", "font.adjust-cell-height", "Line height",
            "Add space between lines in pixels (`2`) or as a percentage (`20%`). Use a negative value to bring lines closer together.", SettingKind.Text)
            {
                Placeholder = "0", NumbersAsNumbers = true,
                Binding = Adjustment((c, a) => c with { AdjustCellHeight = a }),
            },
        new("appearance", "Font", "font.builtin-glyphs", "Built-in glyphs",
            "Zinc draws box lines, blocks, and Powerline shapes itself, so they join up in any font.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.BuiltinGlyphs, (c, v) => c with { BuiltinGlyphs = v }) },
        new("appearance", "Font", "font.adjust-box-thickness", "Line thickness",
            "Adjust built-in lines in pixels (`1` or `-1`) or as a percentage (`20%`).", SettingKind.Text)
            {
                Placeholder = "0", NumbersAsNumbers = true,
                Binding = Adjustment((c, a) => c with { AdjustBoxThickness = a }),
            },
        new("appearance", "Colors", "colors.theme", "Color scheme",
            "Add your own schemes to the themes folder next to config.toml.", SettingKind.Scheme, null)
            { DefaultText = $"{ThemeLibrary.ZincScheme}, or {ThemeLibrary.ZincLightScheme} in light mode" },
        new("appearance", "Colors", "colors.palette-generate", "Match 256 colors to the scheme",
            "Builds the rest of the 256-color palette from the scheme's 16 colors.",
            SettingKind.Toggle)
            {
                Binding = Bind.Bool(c => c.PaletteGeneration.Generate,
                    (c, v) => c with { PaletteGeneration = c.PaletteGeneration with { Generate = v } }),
            },
        new("appearance", "Colors", "colors.palette-harmonious", "Reverse shades in light schemes",
            "Shades run from light to dark. Turn this off for programs that expect dark to light.", SettingKind.Toggle)
            {
                Binding = Bind.Bool(c => c.PaletteGeneration.Harmonious,
                    (c, v) => c with { PaletteGeneration = c.PaletteGeneration with { Harmonious = v } }),
            },
        new("appearance", "Colors", "colors.background", "Background", "", SettingKind.Color)
            { Binding = Bind.Color((c, v) => c with { Theme = c.Theme with { Background = v } }) },
        new("appearance", "Colors", "colors.foreground", "Text", "", SettingKind.Color)
            { Binding = Bind.Color((c, v) => c with { Theme = c.Theme with { Foreground = v } }) },
        new("appearance", "Colors", "colors.cursor", "Cursor", "", SettingKind.Color)
            { Binding = Bind.Color((c, v) => c with { Theme = c.Theme with { Cursor = v } }) },
        new("appearance", "Colors", "colors.cursor-text", "Cursor text",
            "If the scheme doesn't specify a color, the character under a block cursor uses the cell's background color.", SettingKind.Color)
            { Binding = Bind.Color((c, v) => c with { Theme = c.Theme with { CursorText = v } }) },
        new("appearance", "Colors", "colors.selection-background", "Selection background",
            "Without a selection background, Zinc swaps the text and background colors.", SettingKind.Color)
            { Binding = Bind.Color((c, v) => c with { Theme = c.Theme with { SelectionBackground = v } }) },
        new("appearance", "Colors", "colors.selection-foreground", "Selected text",
            "Overrides the text color even when the selection colors are reversed.",
            SettingKind.Color)
            { Binding = Bind.Color((c, v) => c with { Theme = c.Theme with { SelectionForeground = v } }) },
        // A color, or how far the made fill stands from the background (`HeaderLevel`). The window shows the
        // choices in a list with "Custom color" last.
        new("appearance", "Colors", "colors.pane-header", "Pane header background",
            "Sets the background behind pane titles and tabs. Card borders use a stronger shade.", SettingKind.Color)
        {
            Placeholder = "From the background",
            NullLabel = "Same as the terminal",
            Choices =
            [
                new("Same as the terminal", "terminal", "Shades inactive tabs and hides the card border."),
                new("Subtle", "subtle"),
                new("Standard", "standard"),
                new("Strong", "strong"),
            ],
            Binding = Bind.Custom((c, v) => v switch
            {
                string s when Panes.PaneCard.TryLevel(s, out var level) => c with { PaneHeaderColor = null, PaneHeaderLevel = level },
                string s when Config.TryColor(s, out var color) =>
                    c with { PaneHeaderColor = color, PaneHeaderLevel = Panes.HeaderLevel.Standard },
                _ => null,
            }, [Accepts.Choices, Accepts.Text("^auto$"), Accepts.Color]), // "auto" is the older name for "standard"
        },
        new("appearance", "Readability", "colors.minimum-contrast", "Minimum contrast",
            "Text turns black or white if its contrast falls below this ratio. A common accessibility target is 4.5. Set it to 1 to turn this off or 21 to make all text black or white.",
            SettingKind.Number)
            {
                Minimum = 1, Maximum = 21, Step = 0.5,
                Binding = Bind.Number(c => c.MinimumContrast, (c, v) => c with { MinimumContrast = v }),
            },
        new("appearance", "Readability", "colors.bold-is-bright", "Bold in bright colors",
            "Uses the bright versions of the first eight colors for bold text.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.BoldIsBright, (c, v) => c with { BoldIsBright = v }) },
        new("appearance", "Readability", "colors.bold", "Bold text color", "Applies only to bold text that uses the default text color.", SettingKind.Color)
            { Placeholder = "Same as the text", Binding = Bind.Color((c, v) => c with { BoldColor = v }) },
        new("appearance", "Readability", "colors.faint-opacity", "Faint text",
            "At 1, dim text is as bright as normal text.", SettingKind.Number)
            {
                Minimum = 0.1, Maximum = 1, Step = 0.05,
                Binding = Bind.Number(c => c.FaintOpacity, (c, v) => c with { FaintOpacity = v }),
            },
        new("appearance", "Readability", "colors.find-highlight", "Find highlight", "", SettingKind.Color)
            { Placeholder = "Zinc's yellow", Binding = Bind.Color((c, v) => c with { SearchBackground = v }) },
        new("appearance", "Readability", "colors.find-highlight-current", "Current Find match", "", SettingKind.Color)
            { Placeholder = "Zinc's orange", Binding = Bind.Color((c, v) => c with { SearchSelectedBackground = v }) },
        new("appearance", "Cursor", "terminal.cursor-style", "Cursor shape", "Programs like Vim can change the cursor shape.",
            SettingKind.Choice)
            {
                Choices = [new("Block", "block"), new("Bar", "bar"), new("Underline", "underline"), new("Hollow block", "block-hollow")],
                Binding = Bind.Custom((c, v) => CursorStyle(v) is { } style ? c with { CursorStyle = style } : null, [Accepts.Choices]),
            },
        new("appearance", "Cursor", "terminal.cursor-blink", "Blinking cursor", "Programs can turn blinking on or off.", SettingKind.Toggle)
            { Binding = Bind.Bool(c => c.CursorBlink, (c, v) => c with { CursorBlink = v }) },
        new("appearance", "Cursor", "colors.cursor-opacity", "Cursor opacity",
            "At 1, the cursor is solid. Lower values let the character under a block cursor show in its own color.", SettingKind.Number)
            {
                Minimum = 0.1, Maximum = 1, Step = 0.05,
                Binding = Bind.Number(c => c.CursorOpacity, (c, v) => c with { CursorOpacity = v }),
            },
        new("appearance", "Cursor", "terminal.cursor-style-at-prompt", "Cursor at the prompt",
            "Requires shell integration. Programs can still override the cursor shape.",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Same as cursor shape", "same"), new("Bar", "bar"), new("Block", "block"),
                    new("Underline", "underline"), new("Hollow block", "block-hollow"),
                ],
                Binding = Bind.Custom((c, v) => v switch
                {
                    string s when s.Equals("same", StringComparison.OrdinalIgnoreCase) => c with { CursorStyleAtPrompt = null },
                    _ when CursorStyle(v) is { } style => c with { CursorStyleAtPrompt = style },
                    _ => null,
                }, [Accepts.Choices]),
            },
        new("appearance", "Window", "window.appearance", "Light or dark",
            "Restart Zinc to change the window theme. With \"Follow light and dark mode\" on, the terminal switches schemes right away.", SettingKind.Choice)
            {
                Choices =
                [
                    new("Same as Windows", "system", "Zinc follows \"Choose your mode\" in Windows Settings > Personalization > Colors."),
                    new("Light", "light"),
                    new("Dark", "dark"),
                ],
                Binding = Bind.Enum<ChromeAppearance>((c, v) => c with { Appearance = v }),
            },
        new("appearance", "Window", "window.accent", "Accent color",
            "Colors selections, focus lines, switches, and buttons. Restart Zinc to apply.", SettingKind.Choice)
            {
                Choices =
                [
                    new("Zinc green", "zinc"),
                    new("Windows accent color", "windows", "Zinc uses the accent color from Windows Settings > Personalization > Colors."),
                ],
                Binding = Bind.Custom((c, v) => v switch
                {
                    "zinc" => c with { ZincAccent = true },
                    "windows" => c with { ZincAccent = false },
                    _ => null,
                }, [Accepts.Choices]),
            },
        new("appearance", "Background", "window.backdrop", "Window background", "",
            SettingKind.Choice)
            {
                Choices =
                [
                    new("Mica", "mica", "Uses your wallpaper for a tint and keeps the window opaque."),
                    new("Acrylic (frosted)", "acrylic", "Blurs the windows behind Zinc."),
                    new("Clear", "none", "Shows the windows behind Zinc without blurring them."),
                ],
                Binding = Bind.Enum<WindowBackdrop>((c, v) => c with { Backdrop = v }),
            },
        new("appearance", "Background", "window.backdrop-tint", "Window tint",
            "Lower values make acrylic and clear backgrounds more transparent.",
            SettingKind.Number)
            {
                Minimum = 0, Maximum = 1, Step = 0.05,
                Binding = Bind.Number(c => c.BackdropTint, (c, v) => c with { BackdropTint = v }),
            },
        new("appearance", "Background", "window.backdrop-color", "Window tint color",
            "Applies to acrylic and clear backgrounds.", SettingKind.Color)
            {
                NullLabel = "Use the terminal's background", Placeholder = "The terminal's background",
                Binding = Bind.Color((c, v) => c with { BackdropColor = v }),
            },
        new("appearance", "Background", "colors.background-opacity", "Terminal background opacity",
            "At 1, the background is solid. Lower values let the window background show behind the text. Colored cells stay solid.",
            SettingKind.Number)
            {
                Minimum = 0, Maximum = 1, Step = 0.05,
                Binding = Bind.Number(c => c.BackgroundOpacity, (c, v) => c with { BackgroundOpacity = v }),
            },
        new("appearance", "Shaders", "shaders.files", "Custom shaders",
            "Add effects like cursor trails or a CRT glow. GLSL shaders written for Ghostty or Shadertoy run in the order listed.",
            SettingKind.Files)
            {
                Expected = "a file path or a list of them",
                Binding = Bind.Paths(Shaders.ShaderPaths.Resolve, (c, v) => c with { ShaderFiles = v }),
            },
        new("appearance", "Shaders", "shaders.animation", "Shader animation", "", SettingKind.Choice)
        {
            Choices =
            [
                new("While focused", true, "Animations pause in unfocused terminals. The text still updates."),
                new("Always", "always", "Animations keep running in unfocused terminals."),
                new("Never", false, "Animated shaders, including cursor effects, only redraw when the terminal changes."),
            ],
            // true and false as booleans or as text, and "always" as text.
            Binding = Bind.Custom((c, v) => (v is string s ? s.Trim().ToLowerInvariant() : v) switch
            {
                true or "true" => c with { ShaderAnimation = ShaderAnimation.Focused },
                false or "false" => c with { ShaderAnimation = ShaderAnimation.Never },
                "always" => c with { ShaderAnimation = ShaderAnimation.Always },
                _ => null,
            }, [Accepts.Choices]),
        },
        new("appearance", "Terminal spacing", "terminal.padding-x", "Left and right padding", "", SettingKind.Number)
        {
            Unit = "pt", Maximum = 100,
            Binding = Padding(c => c.PaddingLeft, (c, a, b) => c with { PaddingLeft = a, PaddingRight = b }),
        },
        new("appearance", "Terminal spacing", "terminal.padding-y", "Top and bottom padding", "", SettingKind.Number)
        {
            Unit = "pt", Maximum = 100,
            Binding = Padding(c => c.PaddingTop, (c, a, b) => c with { PaddingTop = a, PaddingBottom = b }),
        },
        new("appearance", "Terminal spacing", "terminal.padding-balance", "Even padding",
            "Splits extra space evenly between opposite sides. Turn this off to leave it on the right and bottom.",
            SettingKind.Toggle) { Binding = Bind.Bool(c => c.PaddingBalance, (c, v) => c with { PaddingBalance = v }) },
    ];

    // A property, not a field, because a field in another partial file could be read before it's set.
    private static SettingChoice[] WeightChoices =>
    [
        new("Thin", "thin"), new("Extra light", "extra-light"), new("Light", "light"), new("Normal", "normal"),
        new("Medium", "medium"), new("Semibold", "semibold"), new("Bold", "bold"), new("Extra bold", "extra-bold"),
        new("Black", "black"),
    ];

    /// <summary>A font weight by name ("semibold") or number (600).</summary>
    private static SettingBinding Weight(Func<Config, int, Config> set) =>
        Bind.Custom((c, v) => Bind.AsText(v) is { } s && Config.TryWeight(s, out var weight) ? set(c, weight) : null,
            [Accepts.Choices, Accepts.Integer(1, 999)]);

    /// <summary>A size adjustment in pixels (1, -1) or as a percentage ("20%").</summary>
    private static SettingBinding Adjustment(Func<Config, (double Amount, bool Percent), Config> set) =>
        Bind.Custom((c, v) => Bind.AsText(v) is { } s && Config.TryAdjustment(s, out var adjustment) ? set(c, adjustment) : null,
            [Accepts.AnyNumber, Accepts.Text()]);

    /// <summary>A cursor shape's name, with "block_hollow" taken as "block-hollow" (Ghostty's spelling).</summary>
    private static Ghostty.CursorStyle? CursorStyle(object value) =>
        value is string s && Config.TryMode<Ghostty.CursorStyle>(s.Replace('_', '-'), out var style) ? style : null;

    /// <summary>
    /// Padding in points: one number for both sides, or two (<c>[left, right]</c>), each from 0 to the setting's
    /// maximum of 100. The config holds DIPs.
    /// </summary>
    private static SettingBinding Padding(Func<Config, float> first, Func<Config, float, float, Config> set) =>
        Bind.Custom((setting, c, v) =>
        {
            var text = v is List<object> { Count: 1 or 2 } pair ? string.Join(",", pair.Select(Bind.AsText)) : Bind.AsText(v);

            // The range is checked in points, as written, because converting the DIPs back gives 100.0000076 for 100.
            var inRange = text?.Split(',', StringSplitOptions.TrimEntries).All(p =>
                double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var points) &&
                points >= setting.Minimum && points <= setting.Maximum) == true;
            return inRange && Config.TryPadding(text!, out var a, out var b) ? set(c, a, b) : null;
        }, [Accepts.Number(), Accepts.List([Accepts.Number()], 1, 2)], c => Bind.Tidy(first(c) * 72 / 96));
}
