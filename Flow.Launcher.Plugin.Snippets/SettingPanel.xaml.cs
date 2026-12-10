using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Collections.Generic;
using Flow.Launcher.Plugin.Snippets.Sqlite;
using Flow.Launcher.Plugin.Snippets.Util;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Flow.Launcher.Plugin.Snippets;

public partial class SettingPanel : UserControl
{
    private sealed class MarkdownDestinationOption
    {
        public string DisplayName { get; init; }
        public string FolderName { get; init; }
    }

    private PluginInitContext _context;
    private Settings _settings;
    private SnippetManage _snippetManage;
    private string _markdownSourcePath;
    private bool _markdownImportInProgress;

    public SettingPanel(PluginInitContext context, Settings settings, SnippetManage snippetManage)
    {
        _context = context;
        _settings = settings;
        _snippetManage = snippetManage;
        InitializeComponent();

        // ComboBoxStorageMode.SelectedIndex = _settings.StorageType == StorageType.Sqlite ? 1 : 0;
        CheckBoxAutoPaste.IsChecked = _settings.AutoPasteEnabled;
        CheckBoxDynamicVariables.IsChecked = _settings.DynamicVariables;


        CbKeywordMatchMode.Items.Add(_context.API.GetTranslation("snippets_plugin_keyword_like"));
        CbKeywordMatchMode.Items.Add(_context.API.GetTranslation("snippets_plugin_keyword_fuzzy"));
        CbKeywordMatchMode.SelectedIndex = (int)_settings.KeywordMatchMode;

        var searchFolderModes = (SearchFolderMode[])Enum.GetValues(typeof(SearchFolderMode));
        if ((int)_settings.SearchFolderMode >= searchFolderModes.Length)
        {
            _settings.SearchFolderMode = 0;
            _context.API.SavePluginSettings();
        }

        for (var i = 0; i < searchFolderModes.Length; i++)
            CbSearchFolderMode.Items.Add(_context.API.GetTranslation($"snippets_plugin_search_folder_mode_{i}"));
        CbSearchFolderMode.SelectedIndex = (int)_settings.SearchFolderMode;

        CbDisplayFolder.IsChecked = _settings.DisplayFolder;
        if (_settings.DisplayFolder)
        {
            CbDisplayFolderIcon.IsChecked = _settings.DisplayFolderIcon;
            CbDisplayFolderIcon.IsEnabled = true;
        }
        else
        {
            // 显示文件夹 未勾选时, 显示文件夹图标 强制取消并禁用
            CbDisplayFolderIcon.IsChecked = false;
            CbDisplayFolderIcon.IsEnabled = false;
            _settings.DisplayFolderIcon = false;
        }

        _initCopyView();
    }

    private void _initCopyView()
    {
        // ClipboardUtils.CopyMethod
        ComboBoxCopyMethod.Items.Add("0. Flow Launcher API");
        ComboBoxCopyMethod.Items.Add("1. Dotnet API");
        ComboBoxCopyMethod.Items.Add("2. Win32 Native API");
        ComboBoxCopyMethod.SelectedIndex = _settings.CopyMethod >= 3 ? 0 : _settings.CopyMethod;

        // Auto Paste
        AutoPasteConfigPanel.IsEnabled = _settings.AutoPasteEnabled;
        TbAutoPasteDelayMs.Text = $"{_settings.PasteDelayMs}";

        var methods = AutoPasteHelper.AutoPasteMethods();
        foreach (var method in methods)
        {
            CbAutoPasteMethod.Items.Add(method);
        }

        if (_settings.AutoPasteMethod >= methods.Length)
        {
            // reset to default
            _settings.AutoPasteMethod = 0;
            _context.API.SavePluginSettings();
        }

        CbAutoPasteMethod.SelectedIndex = _settings.AutoPasteMethod;


        CbSendVMethod.Items.Add("Simple");
        CbSendVMethod.Items.Add("Native");
        if (_settings.SendCtrlVMethod >= 2)
        {
            _settings.SendCtrlVMethod = 0;
            _context.API.SavePluginSettings();
        }

        CbSendVMethod.SelectedIndex = _settings.SendCtrlVMethod;
    }

    private void ButtonOpenManage_OnClick(object sender, RoutedEventArgs e)
    {
        // FormWindows.ShowWindows(_publicApi, _snippetManage);
        SettingWindow.Show(_context, _snippetManage);

        /*var fw = new FormWindows(_publicApi, _snippetManage)
        {
            // Title = _publicApi.GetTranslation("snippets_plugin_manage_snippets"),
            // WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
            // WindowState = WindowState.Normal,
            // ResizeMode = ResizeMode.NoResize,
            // ShowInTaskbar = false
        };
        fw.ShowDialog();*/
    }

    private void ButtonResetSort_OnClick(object sender, RoutedEventArgs e)
    {
        _snippetManage.ResetAllScore();
    }

    private void ButtonClear_OnClick(object sender, RoutedEventArgs e)
    {
        var result = _context.API.ShowMsgBox(_context.API.GetTranslation("snippets_plugin_clear_confirm"),
            button: MessageBoxButton.YesNo, icon: MessageBoxImage.Question, defaultResult: MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
        {
            _snippetManage.Clear();
            _snippetManage.CleanFolders();
        }
    }

    private void ButtonImport_OnClick(object sender, RoutedEventArgs e)
    {
        // select .json file
        var dialog = new OpenFileDialog
        {
            Filter = "Json file (*.json)|*.json",
            Title = _context.API.GetTranslation("snippets_plugin_select_json_file"),
            Multiselect = false
        };

        if (dialog.ShowDialog() != true) return;

        var file = dialog.FileName;

        if (!File.Exists(file))
        {
            _context.API.ShowMsgError(_context.API.GetTranslation("snippets_plugin_error"),
                _context.API.GetTranslation("snippets_plugin_file_not_found"));
            return;
        }

        Task.Run(() =>
        {
            var sms = FileUtil.ReadSnippets(file);
            foreach (var sm in sms)
            {
                _snippetManage.Add(sm.Name, sm.Value, folderId: sm.FolderId);
            }
        });
    }

    private void ButtonImportMarkdownFile_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Markdown file (*.md)|*.md",
            Title = _context.API.GetTranslation("snippets_plugin_select_markdown_file"),
            Multiselect = false,
        };
        if (dialog.ShowDialog() == true)
            SelectMarkdownSource(dialog.FileName, isDirectory: false);
    }

    private void ButtonImportMarkdownDirectory_OnClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = _context.API.GetTranslation("snippets_plugin_select_markdown_directory"),
            UseDescriptionForTitle = true,
        };
        if (dialog.ShowDialog() == Forms.DialogResult.OK)
            SelectMarkdownSource(dialog.SelectedPath, isDirectory: true);
    }

    private void SelectMarkdownSource(string sourcePath, bool isDirectory)
    {
        _markdownSourcePath = sourcePath;
        TbMarkdownSourcePath.Text = sourcePath;

        var options = new List<MarkdownDestinationOption>
        {
            new()
            {
                DisplayName = _context.API.GetTranslation("snippets_plugin_markdown_destination_unfiled"),
                FolderName = null,
            },
        };

        var folders = _snippetManage.ListFolders();
        foreach (var folder in folders)
        {
            if (options.Any(option => string.Equals(option.FolderName, folder.Name,
                    StringComparison.OrdinalIgnoreCase)))
                continue;

            options.Add(new MarkdownDestinationOption { DisplayName = folder.Name, FolderName = folder.Name });
        }

        var defaultFolderName = isDirectory ? GetDirectoryName(sourcePath) : null;
        var defaultOption = options.FirstOrDefault(option => string.Equals(option.FolderName, defaultFolderName,
            StringComparison.OrdinalIgnoreCase));
        if (defaultFolderName != null && defaultOption == null)
        {
            defaultOption = new MarkdownDestinationOption
            {
                DisplayName = defaultFolderName,
                FolderName = defaultFolderName,
            };
            options.Insert(1, defaultOption);
        }

        CbMarkdownDestinationFolder.ItemsSource = options;
        CbMarkdownDestinationFolder.SelectedItem = defaultOption ?? options[0];
        MarkdownImportOptionsPanel.Visibility = Visibility.Visible;
    }

    private static string GetDirectoryName(string directoryPath)
    {
        var normalizedPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directoryPath));
        var name = Path.GetFileName(normalizedPath);
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private async void ButtonStartMarkdownImport_OnClick(object sender, RoutedEventArgs e)
    {
        if (_markdownImportInProgress || string.IsNullOrWhiteSpace(_markdownSourcePath) ||
            CbMarkdownDestinationFolder.SelectedItem is not MarkdownDestinationOption destination)
            return;

        _markdownImportInProgress = true;
        ButtonStartMarkdownImport.IsEnabled = false;
        try
        {
            await ImportMarkdown(_markdownSourcePath, destination.FolderName);
        }
        finally
        {
            _markdownImportInProgress = false;
            ButtonStartMarkdownImport.IsEnabled = true;
        }
    }

    private async Task ImportMarkdown(string sourcePath, string folderName)
    {

        try
        {
            var read = await Task.Run(() => MarkdownImportService.Read(sourcePath));
            var write = read.Items.Count == 0
                ? new MarkdownImportWriteResult()
                : await Task.Run(() => _snippetManage.ImportMarkdown(read.Items, folderName));
            var summary = string.Format(
                _context.API.GetTranslation("snippets_plugin_markdown_import_summary"),
                write.ImportedCount, write.SkippedCount + read.DuplicateCount, read.EmptyCount, read.Issues.Count);
            if (read.Issues.Count > 0)
            {
                summary += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine,
                    read.Issues.Select(issue => $"{issue.SourcePath}: {issue.Reason}"));
            }
            _context.API.ShowMsgBox(summary, _context.API.GetTranslation("snippets_plugin_markdown_import_title"),
                icon: MessageBoxImage.Information);
        }
        catch (Exception error)
        {
            _context.API.ShowMsgError(_context.API.GetTranslation("snippets_plugin_error"), error.Message);
        }
    }

    private void ButtonExport_OnClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Json file (*.json)|*.json",
            Title = _context.API.GetTranslation("snippets_plugin_save_json_file"),
            FileName = "snippets.json"
        };
        if (dialog.ShowDialog() != true) return;
        var file = dialog.FileName;
        var list = _snippetManage.List();
        Task.Run(() => FileUtil.WriteSnippets(file, list));
    }

    private void CbKeywordMatchMode_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = CbKeywordMatchMode.SelectedIndex;
        if (Enum.IsDefined(typeof(KeywordMatchMode), index))
        {
            var keywordMatchMode = ((KeywordMatchMode[])Enum.GetValues(typeof(KeywordMatchMode)))[index];
            _settings.KeywordMatchMode = keywordMatchMode;
            _snippetManage.SetKeywordMatchMode(keywordMatchMode);
            _context.API.SavePluginSettings();
        }
    }

    private void CbSearchFolderMode_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = CbSearchFolderMode.SelectedIndex;
        if (Enum.IsDefined(typeof(SearchFolderMode), index))
        {
            _settings.SearchFolderMode = ((SearchFolderMode[])Enum.GetValues(typeof(SearchFolderMode)))[index];
            _context.API.SavePluginSettings();
        }
    }


    private void DisplayFolder_Checked(object sender, RoutedEventArgs e)
    {
        _settings.DisplayFolder = true;
        CbDisplayFolderIcon.IsEnabled = true;
        _context.API.SavePluginSettings();
    }

    private void DisplayFolder_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.DisplayFolder = false;
        // 显示文件夹取消勾选时, 显示文件夹图标一并取消且不可勾选
        CbDisplayFolderIcon.IsChecked = false;
        CbDisplayFolderIcon.IsEnabled = false;
        _context.API.SavePluginSettings();
    }


    private void DisplayFolderIcon_Checked(object sender, RoutedEventArgs e)
    {
        _settings.DisplayFolderIcon = true;
        _context.API.SavePluginSettings();
    }

    private void DisplayFolderIcon_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.DisplayFolderIcon = false;
        _context.API.SavePluginSettings();
    }


    private void CheckBoxAutoPaste_Checked(object sender, RoutedEventArgs e)
    {
        AutoPasteDelayPanel.IsEnabled = true;
        AutoPasteConfigPanel.IsEnabled = true;
        
        _settings.AutoPasteEnabled = true;
        _context.API.SavePluginSettings();
        
        
    }

    private void CheckBoxAutoPaste_Unchecked(object sender, RoutedEventArgs e)
    {
        AutoPasteDelayPanel.IsEnabled = false;
        AutoPasteConfigPanel.IsEnabled = false;
        
        _settings.AutoPasteEnabled = false;
        _context.API.SavePluginSettings();
    }


    private void CheckBoxDynamicVariables_Checked(object sender, RoutedEventArgs e)
    {
        _settings.DynamicVariables = true;
        _context.API.SavePluginSettings();
    }

    private void CheckBoxDynamicVariables_Unchecked(object sender, RoutedEventArgs e)
    {
        _settings.DynamicVariables = false;
        _context.API.SavePluginSettings();
    }


    private void ButtonSaveSettings_OnClick(object sender, RoutedEventArgs e)
    {
        var delayMs = TbAutoPasteDelayMs.Text.Trim();
        if (int.TryParse(delayMs, out var result))
        {
            _settings.PasteDelayMs = result;
            _context.API.SavePluginSettings();
        }
    }


    private void AutoPasteDelayMsTextBox(object sender, TextCompositionEventArgs e)
    {
        var text = e.Text;
        if (string.IsNullOrEmpty(text))
        {
            e.Handled = false;
        }
        else
        {
            var regex = NumberRegex();
            e.Handled = regex.IsMatch(text);
        }
    }

    private void ComboBoxCopyMethod_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var index = ComboBoxCopyMethod.SelectedIndex;
        if (Enum.IsDefined(typeof(ClipboardUtils.CopyMethod), index))
        {
            _settings.CopyMethod = index;
            _context.API.SavePluginSettings();
        }
    }

    private void CbAutoPasteMethod_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var methods = AutoPasteHelper.AutoPasteMethods();
        var idx = CbAutoPasteMethod.SelectedIndex;
        if (idx >= methods.Length) return;
        _settings.AutoPasteMethod = idx;
        _context.API.SavePluginSettings();
    }

    private void CbSendVMethod_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var idx = CbSendVMethod.SelectedIndex;
        if (idx >= 2) return;
        _settings.SendCtrlVMethod = idx;
        _context.API.SavePluginSettings();
    }

    [GeneratedRegex("[^0-9]+")]
    private static partial Regex NumberRegex();
}
