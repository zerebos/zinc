using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Zinc.Settings;
using Zinc.Terminal;

namespace Zinc;

/// <summary>
/// The "Settings backup" card on General. Export settings writes the config, color schemes, shaders and the session into one
/// zip. Import settings asks first, and Core's <see cref="SettingsBackup"/> saves what's there into backups\ before
/// writing. The config watcher applies an imported config, and an imported session waits for the next start.
/// </summary>
internal sealed partial class SettingsWindow
{
    // The last export or import's outcome, kept across renders because an import's config reload re-renders the page.
    private string? _backupStatus;
    private string? _backupStatusFile;

    private static string BackupVersion => TerminalSession.Version.Replace("zinc ", "");

    private string ConfigFolder => Path.GetDirectoryName(Path.GetFullPath(_config.Path))!;

    private Border BackupCard() =>
        CatalogRow(SettingsCardId.SettingsBackup, ButtonRow(("Export settings", () => _ = ExportSettings()), ("Import settings", () => _ = ImportSettings())));

    /// <summary>The last export or import's outcome, which <see cref="AddCard"/> puts under the backup card.</summary>
    private void BackupStatus()
    {
        if (_backupStatus != null)
        {
            var note = Note(_backupStatus);
            _page.Children.Add(note);
            if (_backupStatusFile is { } file)
            {
                _page.Children.Add(new HyperlinkButton
                {
                    Content = "Open folder",
                    Padding = new Thickness(2, 2, 0, 0),
                    Command = new RelayCommand(() => Reveal(file)),
                });
            }
        }
    }

    private void ShowBackupStatus(string text, string? file = null)
    {
        _backupStatus = text;
        _backupStatusFile = file;
        Render();
    }

    private async Task ExportSettings()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = $"Zinc settings {DateTime.Now:yyyy-MM-dd}" };
            picker.FileTypeChoices.Add("Zip file", [".zip"]);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (await picker.PickSaveFileAsync() is not { } file)
            {
                return;
            }

            App.Instance.SaveSessionNow(); // update the saved layout if Zinc is saving windows
            int count;
            using (var stream = new FileStream(file.Path, FileMode.Create, FileAccess.Write))
            {
                count = SettingsBackup.Write(stream, ConfigFolder, App.Instance.SessionPath, BackupVersion, DateTimeOffset.Now);
            }

            // Includes, shaders and shader folders that the config names outside its own folder aren't in the zip, so
            // the status asks the user to copy them.
            var leftOut = SettingsBackup.LeftOut(_config);
            Log.Write($"backup: exported {count} files to {file.Path}; left out {leftOut.Count}: {string.Join(", ", leftOut)}");
            ShowBackupStatus($"Exported {Files(count)} to {file.Path}." + (leftOut.Count == 0 ? "" :
                $" The zip excludes files outside the settings folder. Copy these separately if you're moving to another PC: {string.Join(", ", leftOut)}."), file.Path);
        }
        catch (Exception ex)
        {
            Log.Write($"backup: export failed: {ex}");
            ShowBackupStatus($"Couldn't export your settings. {AsSentence(ex.Message)} Try saving to another folder.");
        }
    }

    private async Task ImportSettings()
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.FileTypeFilter.Add(".zip");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (await picker.PickSingleFileAsync() is not { } file)
            {
                return;
            }

            using var stream = new MemoryStream(await File.ReadAllBytesAsync(file.Path));
            var (contents, problem) = SettingsBackup.Read(stream);
            if (contents == null)
            {
                await new ContentDialog
                {
                    Title = "Can't import this file",
                    Content = problem,
                    CloseButtonText = "Close",
                    XamlRoot = _page.XamlRoot,
                }.ShowAsync();
                return;
            }

            var keepsSessions = App.Instance.SessionPath != null;
            var items = contents.ImportItems(keepsSessions).ToList();
            var confirm = new ContentDialog
            {
                Title = items.Count > 0 ? "Import settings?" : "Nothing to import",
                Content = ImportSummary(contents, items, keepsSessions),
                PrimaryButtonText = items.Count > 0 ? "Import settings" : "",
                CloseButtonText = items.Count > 0 ? "Cancel" : "Close",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = _page.XamlRoot,
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            stream.Position = 0;
            var result = SettingsBackup.Import(stream, ConfigFolder, App.Instance.SessionPath, BackupVersion, DateTimeOffset.Now);
            Log.Write($"backup: imported {result.Files} files from {file.Path}{(result.Session ? " and a session for the next start" : "")}, " + $"skipped {result.Skipped}; before: {result.SafetyCopy}");
            ShowBackupStatus(ImportDone(result), result.SafetyCopy);
        }
        catch (ImportFailedException ex)
        {
            // The import stopped partway, so some files are the backup's and the rest are not imported.
            Log.Write($"backup: import failed after {ex.Written} files: {ex}");
            ShowBackupStatus($"Import stopped after {Files(ex.Written)}. {AsSentence(ex.Message)} Import {Path.GetFileName(ex.SafetyCopy)} to restore your previous settings.", ex.SafetyCopy);
        }
        catch (Exception ex)
        {
            Log.Write($"backup: import failed: {ex}");
            ShowBackupStatus($"Couldn't import settings. {AsSentence(ex.Message)} Your settings haven't changed.");
        }
    }

    private static string Files(int count) => count == 1 ? "1 file" : $"{count} files";

    /// <summary>What an import did, for the row's status.</summary>
    private static string ImportDone(ImportResult result)
    {
        var done = result.Files > 0 ? $"Imported {Files(result.Files)}." : result.Session ? "Imported the window layout." : "No settings were imported.";
        var windows = result.Session ? " The imported layout will replace your saved layout the next time Zinc starts." : "";
        var skipped = result.Skipped > 0 ? $" Zinc skipped {Files(result.Skipped)} with unsupported names or paths." : "";
        return $"{done}{windows}{skipped} Your previous settings are in {Path.GetFileName(result.SafetyCopy)}.";
    }

    /// <summary>What an import will do, for the question before it.</summary>
    private static FrameworkElement ImportSummary(BackupContents contents, List<string> items, bool keepsSessions)
    {
        static TextBlock Line(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

        if (items.Count == 0)
        {
            return Line(contents.HasSession
                ? "This backup only contains saved windows. This instance of Zinc can't restore them."
                : "This backup has no settings Zinc can import.");
        }

        var body = new StackPanel { Spacing = 12 };
        if (contents.Made != null || contents.Version != null)
        {
            var date = contents.Made?.LocalDateTime.ToString("D");
            var version = contents.Version is { } v ? $"Zinc {v}" : null;
            var heading = Line(date != null && version != null ? $"{date} ({version})" : date ?? version!);
            heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            body.Children.Add(heading);
        }

        body.Children.Add(Line(string.Join("\n", items.Select(item => $"• {item}"))));
        if (contents.Files.Count > 0)
        {
            body.Children.Add(Line("Zinc backs up your current settings before replacing files with matching names. The backup goes in the backups folder next to config.toml."));
        }

        if (contents.HasSession && keepsSessions)
        {
            body.Children.Add(Line("The imported layout will replace your saved layout the next time Zinc starts."));
        }

        return body;
    }

    /// <summary>A list in words, with a serial comma: "a", "a and b", "a, b, and c".</summary>
    private static string JoinAnd(IReadOnlyList<string> parts) => parts.Count switch
    {
        0 => "",
        1 => parts[0],
        2 => $"{parts[0]} and {parts[1]}",
        _ => string.Join(", ", parts.Take(parts.Count - 1)) + ", and " + parts[^1],
    };
}
