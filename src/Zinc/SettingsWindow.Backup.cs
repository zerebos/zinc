using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Zinc.Settings;
using Zinc.Terminal;

namespace Zinc;

/// <summary>
/// About's "Settings backup" card. Export settings writes the config, color schemes, shaders and the session into one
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

            App.Instance.SaveSessionNow(); // the windows as they are now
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
                $" Your settings also use files outside Zinc's settings folder, which the zip file leaves out: {string.Join(", ", leftOut)}. " +
                "Copy them yourself to take them to another PC."), file.Path);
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

            var confirm = new ContentDialog
            {
                Title = "Import settings?",
                Content = new TextBlock { Text = ImportSummary(contents, App.Instance.SessionPath != null), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = "Import settings",
                CloseButtonText = "Cancel",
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
            ShowBackupStatus($"The import stopped partway. {AsSentence(ex.Message)} Your settings from before are in " + $"{Path.GetFileName(ex.SafetyCopy)}. Import that file to go back.", ex.SafetyCopy);
        }
        catch (Exception ex)
        {
            Log.Write($"backup: import failed: {ex}");
            ShowBackupStatus($"Couldn't import the settings. {AsSentence(ex.Message)} Nothing was changed. Check that the file can be opened, and try again.");
        }
    }

    private static string Files(int count) => count == 1 ? "1 file" : $"{count} files";

    /// <summary>What an import did, for the row's status.</summary>
    private static string ImportDone(ImportResult result)
    {
        // TODO: we should do proper i18n with pluralization at some point
        var done = result.Files > 0
            ? $"Imported {Files(result.Files)}." + (result.Session ? " The windows from the backup open the next time Zinc starts." : "")
            : result.Session ? "Imported the windows from the backup. They open the next time Zinc starts." : "Imported nothing, because the backup has no settings.";
        var skipped = result.Skipped > 0
            ? result.Skipped == 1
                ? " 1 file in the backup wasn't restored, because Zinc doesn't use it. That file comes from a newer version of Zinc, or it isn't a setting."
                : $" {Files(result.Skipped)} in the backup weren't restored, because Zinc doesn't use them. Those files come from a newer version of Zinc, or they aren't settings."
            : "";
        return $"{done}{skipped} Your settings from before are in {Path.GetFileName(result.SafetyCopy)}.";
    }

    /// <summary>What an import will do, for the question before it.</summary>
    private static string ImportSummary(BackupContents contents, bool keepsSessions)
    {
        var from = contents.Made is { } made
            ? $"This backup was made on {made.LocalDateTime:d}{(contents.Version != null ? $" by Zinc {contents.Version}" : "")}. "
            : "";
        var parts = new List<string>();
        if (contents.Count("themes") is > 0 and var schemes)
        {
            parts.Add(schemes == 1 ? "1 color scheme" : $"{schemes} color schemes");
        }

        if (contents.Count("shaders") is > 0 and var shaders)
        {
            parts.Add(shaders == 1 ? "1 shader" : $"{shaders} shaders");
        }

        var adds = parts.Count > 0
            ? $" The backup also adds {JoinAnd(parts)}, which replace any of yours with the same names. The rest of yours stay."
            : "";
        var windows = contents.HasSession && keepsSessions ? " The windows in the backup open the next time Zinc starts." : "";
        return $"{from}Importing replaces your settings. They're saved first, in the backups folder next to config.toml.{adds}{windows}";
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
