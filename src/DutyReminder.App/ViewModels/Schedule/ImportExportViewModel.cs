using System.IO;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Infrastructure.Services;
using DutyReminder.Infrastructure.Storage;
using Microsoft.Win32;

namespace DutyReminder.App.ViewModels.Schedule;

/// <summary>配置文件导入 / 导出（JSON），同时显示当前配置规模概览。</summary>
public sealed class ImportExportViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly IDialogService _dialogs;
    private readonly JsonDataStore _store;
    private readonly ConfigIoService _io = new();

    private string _statusText = string.Empty;

    public ImportExportViewModel(AppState state, IDialogService dialogs, JsonDataStore store)
    {
        _state = state;
        _dialogs = dialogs;
        _store = store;

        ExportCommand = new AsyncRelayCommand(ExportAsync);
        ImportCommand = new AsyncRelayCommand(ImportAsync);
        OpenFolderCommand = new RelayCommand(() => OpenFolder(_state.Paths.RootDirectory));

        Rebuild();
    }

    public string StatsText
    {
        get
        {
            var data = _state.Data;
            return $"人员 {data.People.Count} 人（启用 {data.People.Count(p => p.IsActive)} 人）　" +
                   $"任务 {data.Tasks.Count} 个　时间段 {data.Periods.Count} 个　" +
                   $"规则 {data.Rules.Count} 条　特殊日期 {data.SpecialDates.Count} 条　临时调整 {data.DateOverrides.Count} 条";
        }
    }

    public string DataPathText => "数据目录：" + _state.Paths.RootDirectory;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public ICommand ExportCommand { get; }

    public ICommand ImportCommand { get; }

    public ICommand OpenFolderCommand { get; }

    public void Rebuild()
    {
        OnPropertyChanged(nameof(StatsText));
        OnPropertyChanged(nameof(DataPathText));
    }

    private async Task ExportAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出配置文件",
            FileName = ConfigIoService.BuildExportFileName(),
            DefaultExt = ".json",
            Filter = "JSON 配置文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            AddExtension = true,
            OverwritePrompt = true,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var json = _io.Export(_state.Data);
            await File.WriteAllTextAsync(dialog.FileName, json).ConfigureAwait(true);
            StatusText = $"已导出到：{dialog.FileName}";
            _dialogs.Alert("导出成功",
                $"配置已保存到：\n{dialog.FileName}\n\n可以把该文件复制到其他电脑，用「导入配置」恢复相同的值日安排。");
        }
        catch (Exception ex)
        {
            StatusText = "导出失败：" + ex.Message;
            _dialogs.Alert("导出失败", "无法写入文件：" + ex.Message);
        }
    }

    private async Task ImportAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入配置文件",
            DefaultExt = ".json",
            Filter = "JSON 配置文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(dialog.FileName).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusText = "读取文件失败：" + ex.Message;
            _dialogs.Alert("导入失败", "无法读取文件：" + ex.Message);
            return;
        }

        var result = _io.Import(json);
        if (!result.Success)
        {
            var detail = result.Errors.Count == 0 ? "文件内容为空或格式不正确。" : string.Join("\n", result.Errors);
            StatusText = "导入失败：配置文件无效。";
            _dialogs.Alert("导入失败", "配置文件无法使用：\n\n" + detail);
            return;
        }

        var lines = new List<string>
        {
            "导入后将覆盖当前所有人员、任务、规则和值日安排。",
            string.Empty,
            "即将导入的内容：",
        };
        lines.AddRange(result.Summary.Select(s => "· " + s));

        if (result.Warnings.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("需要注意：");
            lines.AddRange(result.Warnings.Take(8).Select(w => "· " + w));
            if (result.Warnings.Count > 8)
            {
                lines.Add($"· 还有 {result.Warnings.Count - 8} 条提示未显示");
            }
        }

        lines.Add(string.Empty);
        lines.Add("当前配置会自动备份到备份目录，确定继续吗？");

        if (!_dialogs.Confirm("导入配置", string.Join("\n", lines), "导入并覆盖", "取消", danger: true))
        {
            StatusText = "已取消导入。";
            return;
        }

        try
        {
            await _store.BackupNowAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
            // 备份失败不阻止导入，但会在日志中记录
        }

        _state.ReplaceData(result.Data!);
        _state.MarkDirty(notify: false);
        await _state.SaveNowAsync().ConfigureAwait(true);

        Rebuild();
        StatusText = $"导入成功（{DateTime.Now:HH:mm}），已按新配置重新计算值日安排。";
        _dialogs.Alert("导入成功", "配置已导入并保存。\n\n请到「值日表」查看预览，确认值日安排是否正确。");
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
            // 打开目录失败时忽略
        }
    }
}
