using System;
using Flow.Launcher.Plugin.Snippets.Sqlite;

namespace Flow.Launcher.Plugin.Snippets;

public class Settings : BaseModel
{
    /// <summary>
    /// remove in next version
    /// </summary>
    [Obsolete]
    public StorageType StorageType { get; set; } = StorageType.Sqlite;

    /// <summary>
    /// Search Mode
    /// </summary>
    public KeywordMatchMode KeywordMatchMode { get; set; } = KeywordMatchMode.Sql_Like;

    /// <summary>
    /// copy method
    /// </summary>
    public int CopyMethod { get; set; } = (int)Util.ClipboardUtils.CopyMethod.Win32;

    public bool ReliableClipboardMigrated { get; set; }

    internal bool MigrateClipboardBackend()
    {
        if (ReliableClipboardMigrated) return false;
        CopyMethod = (int)Util.ClipboardUtils.CopyMethod.Win32;
        ReliableClipboardMigrated = true;
        return true;
    }

    /// <summary>
    /// Enable Auto Paste Feature
    /// </summary>
    public bool AutoPasteEnabled { get; set; } = true;

    /// <summary>
    /// Delay in milliseconds before pasting
    /// </summary>
    public int PasteDelayMs { get; set; } = 50;

    /// <summary>
    /// Auto Paste Method
    /// </summary>
    public int AutoPasteMethod { get; set; } = 3;

    /// <summary>
    /// Send Ctrl + V Method
    /// </summary>
    public int SendCtrlVMethod { get; set; }

    /// <summary>
    /// Enable Dynamic Variables when value is {{VAR}}
    /// </summary>
    public bool DynamicVariables { get; set; }

    public bool DisplayFolder { get; set; } = true;
    public bool DisplayFolderIcon { get; set; } = true;
    public bool AlwaysShowQuickActions { get; set; } = false;
    public bool QuickActionsAtEnd { get; set; } = false;

    /// <summary>
    /// search folder mode
    /// </summary>
    public SearchFolderMode SearchFolderMode { get; set; }

    /// <summary>
    /// 1.x.x version snippets
    /// </summary>
    // [Obsolete]
    // public Dictionary<string, string> Snippets { get; set; }
}

public enum SearchFolderMode
{
    Disable = 0,
    AutoFolder = 1,
    FolderInFirst = 2,
    FolderInLast = 3
}

public enum StorageType
{
    [Obsolete] JsonSetting,
    Sqlite
}