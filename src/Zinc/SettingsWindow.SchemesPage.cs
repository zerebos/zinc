using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Zinc.Settings;
using Zinc.Terminal;

namespace Zinc;

// The color schemes page is a sub-page of Appearance (or of a profile's page), opened from the Color scheme card. It
// shows the scheme in force (or the light/dark pair) with Edit, and then the library, which works like the shaders
// page's. The library is Store-style, with pills for dark, light or yours, a search, New scheme… and a card per scheme,
// in a grid that only builds the cards in view because there are about 1,200 schemes. A click on a scheme shows it in the
// preview above, and a second click takes it back. Use puts the scheme in place (with a pair, on one side).
internal sealed partial class SettingsWindow
{
    /// <summary>
    /// Whether the color schemes page is shown. <see cref="_schemesProfile"/> says whose scheme it edits, and null means
    /// the global scheme.
    /// </summary>
    private bool _editingSchemes;

    private string? _schemesProfile;

    // The library scheme in the preview, the library as last read, and its filters.
    private string? _previewedScheme;
    private IReadOnlyList<SchemeEntry> _schemeList = [];
    private SchemeKind _schemeKind;
    private string _schemeQuery = "";

    private void OpenSchemes(string? profile)
    {
        // The page can be opened from anywhere, search results included, and it's a sub-page of Appearance or of the
        // profile's page.
        _navigating = true;
        try
        {
            _search.Text = "";
        }
        finally
        {
            _navigating = false;
        }

        _section = profile == null ? "appearance" : "profiles";
        _editing = profile;
        SelectSection(_section);
        _editingShaders = false;
        _editingSchemes = true;
        _schemesProfile = profile;
        _previewedScheme = null;
        _schemeKind = SchemeKind.All;
        _schemeQuery = "";
        PreviewForLibrary(open: true);
        Render();
        _scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    // The scheme of the global settings (null) or of a profile, as config.toml has it. The four members below give where
    // it's written, its own value, what it inherits, and what's in force. A null own value means none, which is Zinc's
    // own pair globally and the inherited scheme in a profile.
    private static IReadOnlyList<string> SchemePath(string? profile) => profile == null ? ["colors", "theme"] : ["profile", profile, "colors", "theme"];

    private string? OwnScheme(string? profile) => (profile == null ? _config.ValueOf("colors.theme") : _config.ValueOf(profile, "colors.theme")) as string;

    private string? InheritedScheme(string? profile) => profile == null ? null : _config.ValueOf("colors.theme") as string;

    private string? ShownScheme(string? profile) => OwnScheme(profile) ?? InheritedScheme(profile);

    /// <summary>
    /// A scheme value's sides. Dark is the scheme, or the dark one of a pair. Light is the light one of a pair, and null
    /// means there's no pair. No value is Zinc's own pair (Lit Cell and Lit Cell Light).
    /// </summary>
    private static (string Dark, string? Light) SchemeSides(string? value)
    {
        value ??= ThemeLibrary.ZincPair;
        return ThemeLibrary.TryParsePair(value, out var light, out var dark) ? (dark, light) : (value, null);
    }

    private void SchemesPage(string? profile)
    {
        var setting = SettingsCatalog.Find("colors.theme")!;
        var path = SchemePath(profile);
        _page.Children.Add(Note(setting.Description + " Click a scheme in the library to preview it, and click it again to stop."));

        // ---- In use: the scheme, or the pair that follows light and dark mode.
        var reset = ResetArrow(setting.Label, profile == null ? $"Back to Zinc's own: {setting.DefaultText}" : "Back to the scheme every profile inherits");
        reset.Click += (_, _) => Write(path, null);
        var description = DescriptionText();
        var inUse = PartTitle("In use");
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = inUse.Margin, Children = { inUse, reset } };
        inUse.Margin = new Thickness(0);
        inUse.VerticalAlignment = VerticalAlignment.Center;
        _page.Children.Add(title);
        if (profile != null)
        {
            _page.Children.Add(description);
        }

        var quiet = false; // showing values, not changing them
        var (followPanel, follow) = Switch("Follow light and dark mode");
        _page.Children.Add(CardLayout(new TextBlock { Text = "Follow light and dark mode" }, null,
            DescriptionText("Uses two schemes, one for light mode and one for dark mode."), null, null, followPanel));
        var slots = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 4) };
        _page.Children.Add(slots);

        follow.Toggled += (_, _) =>
        {
            if (quiet || _updating)
            {
                return;
            }

            var (dark, _) = SchemeSides(ShownScheme(profile));
            if (follow.IsOn)
            {
                // The scheme in use becomes the dark side, and the light side starts from its counterpart.
                var light = ThemeLibrary.LightCounterpart(dark, _config.Themes.Names()) ?? ThemeLibrary.ZincLightScheme;
                var pair = $"light:{light},dark:{dark}";
                Write(path, profile == null && ThemeLibrary.IsZincPair(pair) ? null : pair); // the global default needs no line
            }
            else
            {
                Write(path, dark);
            }
        };

        // A slot shows one scheme in force, with its tile, which names the scheme, and Edit (the cards' pencil) beside it.
        Border Slot(string label, string about, string name)
        {
            var tile = SchemeTiles.Tile(SchemeTiles.ThemeOf(_config.Themes, name) ?? TerminalTheme.Default, name);
            tile.Width = ControlWidth;
            var edit = new Button
            {
                Content = new FontIcon { Glyph = "\uE70F", FontSize = 14 }, // edit (pencil), as on the cards
                Padding = new Thickness(9, 8, 9, 8),
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            AutomationProperties.SetName(edit, $"Edit {name}");
            ToolTipService.SetToolTip(edit, $"Edit {name}'s colors");
            edit.Click += (_, _) => CustomizeScheme(name, path);
            return CardLayout(new TextBlock { Text = label }, null, DescriptionText(about), null, null,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { tile, edit } });
        }

        // ---- Library: a heading with the count, one toolbar row (pills for dark, light and yours, a search, New scheme and
        // a menu), and a card per scheme in a grid. The heading and the toolbar stay in view once scrolled to
        // (`StickLibraryHeader`).
        var libraryTitle = PartTitle("Library");
        var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        AutomationProperties.SetName(pills, "Kinds of scheme");
        var filter = new TextBox { PlaceholderText = "Search", Text = _schemeQuery, Width = 240, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(filter, "Search schemes");
        var more = new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = 14 }, // more (…)
            Padding = new Thickness(10, 8, 10, 8),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(more, "More");
        AutomationProperties.SetName(more, "More");
        // New scheme makes a copy of the scheme previewed, or else the one in use, or any other picked in "Start from". With
        // a pair, "Use it now" puts the new scheme on the side its starting scheme suits.
        var add = new Button
        {
            Content = new FontIcon { Glyph = "\uE710", FontSize = 14 }, // add (+)
            Padding = new Thickness(10, 8, 10, 8),
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(add, "New scheme…");
        AutomationProperties.SetName(add, "New scheme");
        add.Flyout = NewSchemeFlyout(
            () => _previewedScheme ?? SchemeSides(ShownScheme(profile)).Dark ?? ThemeLibrary.ZincScheme,
            start =>
            {
                var (dark, light) = SchemeSides(ShownScheme(profile));
                return light != null && !(_schemeList.FirstOrDefault(e => e.Name.Equals(start, StringComparison.OrdinalIgnoreCase))?.IsDark ?? true) ? light : dark;
            },
            path,
            () => [.. _schemeList.Select(e => e.Name)]);
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var openFolder = new MenuFlyoutItem { Text = "Open themes folder", Icon = new FontIcon { Glyph = "" } };
        openFolder.Click += (_, _) => OpenThemesFolder();
        var source = new MenuFlyoutItem { Text = "Where Zinc's schemes come from", Icon = new FontIcon { Glyph = "" } };
        source.Click += (_, _) => OpenLink("https://github.com/mbadolato/iTerm2-Color-Schemes");
        menu.Items.Add(openFolder);
        menu.Items.Add(source);
        more.Flyout = menu;
        var pillScroller = new ScrollViewer
        {
            Content = pills,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var toolbar = new Grid
        {
            ColumnSpacing = 8,
            Margin = new Thickness(0, 0, 0, 8),
            ColumnDefinitions = { new() { Width = new GridLength(1, GridUnitType.Star) }, new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } },
            Children = { pillScroller, filter, add, more },
        };
        Grid.SetColumn(filter, 1);
        Grid.SetColumn(add, 2);
        Grid.SetColumn(more, 3);
        var libraryHeader = new StackPanel { Children = { libraryTitle, toolbar } };
        _page.Children.Add(libraryHeader);
        _stickLibrary = () => StickLibraryHeader(libraryHeader);
        var status = DescriptionText("Reading the schemes…");
        _page.Children.Add(status);

        // Cards are made as they come into view. A card scrolled away waits in a pool and comes back showing another
        // scheme, because a card is about 30 elements and three button templates, and making cards anew during a fast
        // scroll leaves gaps. Each card in view has an action that updates it to the current state.
        var shownCards = new Dictionary<UIElement, Action>();
        var spareCards = new Stack<Button>();
        var grid = new ItemsRepeater
        {
            Layout = new UniformGridLayout
            {
                MinItemWidth = 340, // room for the name beside the buttons, and two across at the widest
                MinItemHeight = 138,
                MinRowSpacing = 8,
                MinColumnSpacing = 8,
                ItemsStretch = UniformGridLayoutItemsStretch.Fill,
            },
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
            TabFocusNavigation = KeyboardNavigationMode.Once,
            VerticalCacheLength = 6, // cards ready three screens above and below
        };
        AutomationProperties.SetName(grid, "Schemes");
        _page.Children.Add(grid);

        void UpdateCards()
        {
            foreach (var update in shownCards.Values)
            {
                update();
            }
        }

        bool InForce(string name)
        {
            var (dark, light) = SchemeSides(ShownScheme(profile));
            return name.Equals(dark ?? ThemeLibrary.ZincScheme, StringComparison.OrdinalIgnoreCase) || name.Equals(light, StringComparison.OrdinalIgnoreCase);
        }

        // Puts scheme `name` in place as the scheme, or with a pair, as its light or dark side.
        void Use(string name, bool forLight)
        {
            var (dark, light) = SchemeSides(ShownScheme(profile));
            _previewedScheme = null; // it's in force now, so the preview shows it anyway
            var value = light == null ? name : forLight ? $"light:{name},dark:{dark}" : $"light:{light},dark:{name}";
            Write(path, profile == null && ThemeLibrary.IsZincPair(value) ? null : value); // the global default needs no line
        }

        void Preview(string name)
        {
            _previewedScheme = name.Equals(_previewedScheme, StringComparison.OrdinalIgnoreCase) ? null : name; // previewing the same scheme again stops the preview
            if (_previewedScheme is { } shown)
            {
                PreviewScheme(path, shown);
            }
            else
            {
                RefreshPreview();
            }

            UpdateCards();
        }

        // A card shows the scheme as itself on top (a `SchemeSample`, which is a few colored terminal lines and the scheme's
        // 16 colors as a band). Under the sample are its name, "In use", whose it is, Use and Edit (a pencil). With a
        // light/dark pair, Use is a split button. Its main part puts the scheme on the side it suits (a dark scheme on the
        // dark side, or the other side when it's already there), and its arrow offers both sides. The card is a button,
        // so a click previews (Space too) and Enter uses the scheme. A card is made once and can show any scheme (`Show`),
        // so it can be reused for another.
        (Button Card, Action<SchemeEntry> Show, Action Update) NewCard()
        {
            SchemeEntry entry = null!;
            var sample = new SchemeSample();
            var inUseBadge = new TextBlock
            {
                Text = "✓",
                FontSize = 13,
                Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
                VerticalAlignment = VerticalAlignment.Center,
            };
            var whose = new TextBlock { FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(inUseBadge, "In use");
            // A check when it's in use, the name in the UI font (readable whatever the scheme's contrast, and shortened when
            // the buttons leave it little room), and whose it is.
            var name = new TextBlock { FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var badges = new Grid
            {
                ColumnSpacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new GridLength(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
                Children = { inUseBadge, name, whose },
            };
            Grid.SetColumn(name, 1);
            Grid.SetColumn(whose, 2);
            var forLight = false; // the side the split button's main part sets
            var use = new Button { Content = "Use", MinWidth = 72, VerticalAlignment = VerticalAlignment.Center };
            use.Click += (_, _) => Use(entry.Name, false);
            var forDarkItem = new MenuFlyoutItem { Text = "Use for dark mode" };
            forDarkItem.Click += (_, _) => Use(entry.Name, false);
            var forLightItem = new MenuFlyoutItem { Text = "Use for light mode" };
            forLightItem.Click += (_, _) => Use(entry.Name, true);
            var split = LikePlainButton(new SplitButton
            {
                VerticalAlignment = VerticalAlignment.Center,
                Flyout = new MenuFlyout { Items = { forDarkItem, forLightItem }, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight },
            });
            split.Click += (_, _) => Use(entry.Name, forLight);
            var edit = new Button
            {
                Content = new FontIcon { Glyph = "\uE70F", FontSize = 14 }, // edit (pencil)
                Padding = new Thickness(9, 8, 9, 8),
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            edit.Click += (_, _) => CustomizeScheme(entry.Name, path);
            var footer = new Grid
            {
                ColumnSpacing = 4,
                Padding = new Thickness(12, 6, 6, 6),
                ColumnDefinitions = { new() { Width = new GridLength(1, GridUnitType.Star) }, new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } },
                Children = { badges, use, split, edit },
            };
            Grid.SetColumn(use, 1);
            Grid.SetColumn(split, 1);
            Grid.SetColumn(edit, 2);
            Grid.SetRow(footer, 1);
            var ring = SelectionRing(new Thickness(0));
            Grid.SetRowSpan(ring, 2);
            var card = new Button
            {
                Content = new Grid
                {
                    RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
                    Children = { sample.Element, footer, ring },
                },
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(6),
                Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(1),
            };
            card.Click += (_, _) => Preview(entry.Name);
            card.AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter && ReferenceEquals(e.OriginalSource, card))
                {
                    if (use.Visibility == Visibility.Visible ? use.IsEnabled : split.IsEnabled)
                    {
                        Use(entry.Name, use.Visibility != Visibility.Visible && forLight);
                    }

                    e.Handled = true;
                }
            }), handledEventsToo: true);

            void Update()
            {
                inUseBadge.Visibility = InForce(entry.Name) ? Visibility.Visible : Visibility.Collapsed;
                var (dark, light) = SchemeSides(ShownScheme(profile));
                var pair = light != null;
                use.Visibility = pair ? Visibility.Collapsed : Visibility.Visible;
                split.Visibility = pair ? Visibility.Visible : Visibility.Collapsed;
                if (!pair)
                {
                    use.IsEnabled = !InForce(entry.Name);
                    AutomationProperties.SetName(use, $"Use {entry.Name}");
                }
                else
                {
                    var inDark = entry.Name.Equals(dark, StringComparison.OrdinalIgnoreCase);
                    var inLight = entry.Name.Equals(light, StringComparison.OrdinalIgnoreCase);
                    forLight = !entry.IsDark;
                    if (forLight ? inLight : inDark)
                    {
                        forLight = !forLight; // already on the side it suits, so the main part offers the other
                    }

                    var label = forLight ? "Use for light" : "Use for dark";
                    split.Content = label;
                    split.IsEnabled = !(inDark && inLight);
                    forDarkItem.IsEnabled = !inDark;
                    forLightItem.IsEnabled = !inLight;
                    AutomationProperties.SetName(split, $"{label}: {entry.Name}");
                }

                ring.Visibility = entry.Name.Equals(_previewedScheme, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
            }

            void Show(SchemeEntry shown)
            {
                entry = shown;
                sample.Show(SchemeCatalog.Theme(shown.File));
                name.Text = shown.Name;
                ToolTipService.SetToolTip(name, shown.Name);
                SetText(whose, shown.ReplacesBundled ? "Your copy" : shown.Yours ? "Yours" : "");
                ToolTipService.SetToolTip(whose, shown.ReplacesBundled ? "Your edited copy, used instead of the one Zinc comes with" : null);
                AutomationProperties.SetName(card, shown.Name);
                AutomationProperties.SetHelpText(card, $"{(shown.IsDark ? "Dark" : "Light")} scheme. Space previews it, and Enter uses it.");
                AutomationProperties.SetName(inUseBadge, "In use");
                var editTip = shown.Yours ? "Edit colors" : "Edit colors in your own copy";
                ToolTipService.SetToolTip(edit, editTip);
                AutomationProperties.SetName(edit, $"{editTip}: {shown.Name}");
                Update();
            }

            return (card, Show, Update);
        }

        var cardParts = new Dictionary<Button, (Action<SchemeEntry> Show, Action Update)>();
        grid.ItemTemplate = new SchemeCardFactory(
            data =>
            {
                if (!spareCards.TryPop(out var card))
                {
                    var made = NewCard();
                    card = made.Card;
                    cardParts[card] = (made.Show, made.Update);
                }

                var (show, update) = cardParts[card];
                show((SchemeEntry)data);
                shownCards[card] = update;
                return card;
            },
            element =>
            {
                shownCards.Remove(element);
                if (element is Button card)
                {
                    spareCards.Push(card);
                }
            });

        void FillLibrary()
        {
            var query = _schemeQuery.Trim();
            var ofKind = SchemeCatalog.Filter(_schemeList, _schemeKind, "");
            var shown = SchemeCatalog.Filter(ofKind, SchemeKind.All, query);
            shownCards.Clear();
            grid.ItemsSource = shown.ToList();
            libraryTitle.Text = query.Length > 0 ? $"Library · {shown.Count:N0} of {ofKind.Count:N0} schemes"
                : ofKind.Count == 1 ? "Library · 1 scheme" : $"Library · {ofKind.Count:N0} schemes";
            SetText(status, shown.Count > 0 ? ""
                : query.Length > 0 ? $"Nothing matches \"{query}\"."
                : _schemeKind == SchemeKind.Yours ? "None yet. Editing any scheme's colors, or \"New scheme\" (+), makes one of yours."
                : "No schemes here.");
        }

        foreach (var (kind, label) in new[] { (SchemeKind.All, "All"), (SchemeKind.Dark, "Dark"), (SchemeKind.Light, "Light"), (SchemeKind.Yours, "Yours") })
        {
            // Pills like the Store's, where the one shown is checked (accent).
            var pill = new ToggleButton { Content = label, IsChecked = kind == _schemeKind, CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 5, 16, 6) };
            pill.Click += (_, _) =>
            {
                _schemeKind = kind;
                foreach (var other in pills.Children.OfType<ToggleButton>())
                {
                    other.IsChecked = ReferenceEquals(other, pill);
                }

                FillLibrary();
            };
            pills.Children.Add(pill);
        }

        filter.TextChanged += (_, _) =>
        {
            _schemeQuery = filter.Text;
            FillLibrary();
        };
        filter.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Down && grid.TryGetElement(0) is Control first)
            {
                first.Focus(FocusState.Keyboard);
                e.Handled = true;
            }
        };

        void RefreshInUse()
        {
            var own = OwnScheme(profile);
            var (dark, light) = SchemeSides(ShownScheme(profile));
            reset.Visibility = own != null ? Visibility.Visible : Visibility.Collapsed;
            if (profile != null)
            {
                InheritedText(description, setting, Describe(setting, InheritedScheme(profile)), own != null);
            }

            quiet = true;
            follow.IsOn = light != null;
            quiet = false;
            slots.Children.Clear();
            if (light == null)
            {
                slots.Children.Add(Slot(setting.Label, "", dark));
            }
            else
            {
                slots.Children.Add(Slot("Dark scheme", "Used in dark mode.", dark));
                slots.Children.Add(Slot("Light scheme", "Used in light mode.", light));
            }
        }

        async void LoadLibrary()
        {
            try
            {
                var themes = _config.Themes;
                var list = await Task.Run(() => SchemeCatalog.List(themes));
                if (!_editingSchemes || !_page.Children.Contains(grid))
                {
                    return; // left the page meanwhile
                }

                if (!list.SequenceEqual(_schemeList) || grid.ItemsSource == null)
                {
                    _schemeList = list;
                    FillLibrary();
                }
            }
            catch (Exception ex)
            {
                Log.Crash("listing color schemes", ex);
                SetText(status, $"Couldn't list the schemes. {AsSentence(ex.Message)}");
            }
        }

        _refreshers.Add(() =>
        {
            RefreshInUse();
            UpdateCards();
            LoadLibrary(); // a scheme made, deleted or edited lighter shows up
            if (_previewedScheme is { } previewed)
            {
                PreviewScheme(path, previewed); // a reload shows the config in force, so the previewed scheme goes back on top
            }
        });
        HookLibrarySticking();
        Quietly(RefreshInUse);
        if (_schemeList.Count > 0)
        {
            FillLibrary(); // shows the list as last read at once, and it's read again below
        }

        LoadLibrary();
    }

    /// <summary>
    /// Makes a split button draw like the buttons around it. A split button's halves (and their backgrounds) fill under
    /// its see-through outline, which makes it look lighter than a plain button, whose fill stops inside the outline. So
    /// each part is pulled in by the outline's width. This happens once the template exists, which is on Loaded, or on
    /// the first size change for a button shown later (a split button appears once a light/dark pair is on). A subclass
    /// that overrides OnApplyTemplate isn't an option, because WinUI gives a C# subclass of SplitButton no template and
    /// throws.
    /// </summary>
    private static SplitButton LikePlainButton(SplitButton split)
    {
        void Inset()
        {
            var left = new Thickness(1, 1, 0, 1);
            var right = new Thickness(0, 1, 1, 1);
            foreach (var (part, margin) in new[]
            {
                ("PrimaryBackgroundGrid", left), ("PrimaryButton", left), ("DividerBackgroundGrid", new Thickness(0, 1, 0, 1)),
                ("SecondaryBackgroundGrid", right), ("SecondaryButton", right),
            })
            {
                if (FindPart(split, part) is FrameworkElement element && element.Margin != margin)
                {
                    element.Margin = margin;
                }
            }
        }

        split.Loaded += (_, _) => Inset();
        split.SizeChanged += (_, _) => Inset();
        return split;
    }

    /// <summary>The element named <paramref name="name"/> in <paramref name="root"/>'s template, or null.</summary>
    private static DependencyObject? FindPart(DependencyObject root, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var found } && found == name)
            {
                return child;
            }

            if (FindPart(child, name) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    /// <summary>Opens the themes folder next to config.toml (made if it isn't there yet).</summary>
    private void OpenThemesFolder()
    {
        try
        {
            Directory.CreateDirectory(_config.Themes.UserFolder);
            Process.Start(new ProcessStartInfo(_config.Themes.UserFolder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write($"settings: couldn't open the themes folder: {ex.Message}");
        }
    }

    private static void OpenLink(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write($"settings: couldn't open {url}: {ex.Message}");
        }
    }
}

/// <summary>Builds the color schemes page's cards for its grid as they come into view, and is told when one is dropped.</summary>
internal sealed partial class SchemeCardFactory(Func<object, UIElement> build, Action<UIElement> dropped) : IElementFactory
{
    public UIElement GetElement(ElementFactoryGetArgs args) => build(args.Data);

    public void RecycleElement(ElementFactoryRecycleArgs args) => dropped(args.Element);
}
