namespace Zinc.Settings;

public static partial class SettingsCatalog
{
    /// <summary>A profile's own fields (keys relative to its <c>[profile.&lt;id&gt;]</c> section).</summary>
    public static IReadOnlyList<SettingDef> ProfileFields { get; } =
    [
        new("profiles", "General", "name", "Name", "Shown in menus and tabs.", SettingKind.Text, null)
            { DefaultText = "The detected shell name or the profile ID" },
        new("profiles", "General", "command", "Command", "The shell or program to run when a tab opens.", SettingKind.Text, null)
            { DefaultText = "The detected command or the first available shell (PowerShell 7, Windows PowerShell, then Command Prompt)" },
        new("profiles", "General", "working-directory", "Starting folder", "Use `~` for your home folder or a path like `%USERPROFILE%\\Projects`. In WSL, `~` and paths starting with `/` refer to folders in the Linux distribution.", SettingKind.Text, null)
            { Placeholder = "~", DefaultText = "Your home folder" },
        new("profiles", "General", "icon", "Icon", "Enter the path to an image or leave this blank to use the program's icon.", SettingKind.Text, null)
            { DefaultText = "The program's own icon" },
        new("profiles", "General", "hidden", "Hide from menus", "Saved tabs using this profile still reopen.", SettingKind.Toggle, false),
    ];

    /// <summary>Where Zinc looks for shells (<c>[discover]</c>). The defaults match <see cref="DiscoverySettings"/>'s.</summary>
    public static IReadOnlyList<SettingDef> Discovery { get; } =
    [
        new("profiles", "Find shells on this PC", "discover.wsl", "WSL distributions", "", SettingKind.Toggle, true),
        new("profiles", "Find shells on this PC", "discover.powershell", "PowerShell 7 and Windows PowerShell", "", SettingKind.Toggle, true),
        new("profiles", "Find shells on this PC", "discover.cmd", "Command Prompt", "", SettingKind.Toggle, true),
        new("profiles", "Find shells on this PC", "discover.git-bash", "Git Bash", "", SettingKind.Toggle, true),
        new("profiles", "Find shells on this PC", "discover.msys2", "MSYS2", "", SettingKind.Toggle, true),
        new("profiles", "Find shells on this PC", "discover.visual-studio", "Visual Studio developer shells", "Adds Developer PowerShell and Developer Command Prompt for each installation, including Build Tools.", SettingKind.Toggle, false),
        new("profiles", "Find shells on this PC", "discover.ssh", "SSH hosts", "Reads hosts from `~/.ssh/config`.", SettingKind.Toggle, true),
    ];
}
