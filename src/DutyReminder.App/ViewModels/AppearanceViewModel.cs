using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;

namespace DutyReminder.App.ViewModels;

/// <summary>外观 / 音效设置的应用范围：全局默认或某个时间段。</summary>
public sealed class ScopeOption
{
    public ScopeOption(string label, ReminderPeriod? period)
    {
        Label = label;
        Period = period;
    }

    public string Label { get; }

    public ReminderPeriod? Period { get; }

    public override string ToString() => Label;
}

/// <summary>提醒窗口外观设置。</summary>
public sealed class AppearanceViewModel : PageViewModelBase
{
    private ScopeOption? _selectedScope;
    private string _backgroundText = string.Empty;
    private string _textColorText = string.Empty;
    private string _accentColorText = string.Empty;

    public AppearanceViewModel(AppState state, IDialogService dialogs) : base(state, dialogs)
    {
        PreviewCommand = new RelayCommand(Preview);
        BiggerTitleCommand = new RelayCommand(() => TitleFontSize += 2);
        SmallerTitleCommand = new RelayCommand(() => TitleFontSize -= 2);
        BiggerTaskCommand = new RelayCommand(() => TaskFontSize += 2);
        SmallerTaskCommand = new RelayCommand(() => TaskFontSize -= 2);
        BiggerPersonCommand = new RelayCommand(() => PersonFontSize += 2);
        SmallerPersonCommand = new RelayCommand(() => PersonFontSize -= 2);
        ApplyLightThemeCommand = new RelayCommand(() => ApplyTheme("#FDF6EC", "#1F2937", "#EA580C"));
        ApplyBlueThemeCommand = new RelayCommand(() => ApplyTheme("#FFFFFF", "#111827", "#2F6FED"));
        ApplyDarkThemeCommand = new RelayCommand(() => ApplyTheme("#1F2937", "#F9FAFB", "#F59E0B"));
        ApplyGreenThemeCommand = new RelayCommand(() => ApplyTheme("#F1F8F3", "#143728", "#15803D"));
        ResetOverrideCommand = new RelayCommand(ResetOverride);

        Refresh();
        BuildScopes();
    }

    public ObservableCollection<ScopeOption> Scopes { get; } = new();

    public ScopeOption? SelectedScope
    {
        get => _selectedScope;
        set
        {
            if (!SetProperty(ref _selectedScope, value))
            {
                return;
            }

            var display = CurrentDisplay;
            _backgroundText = display.BackgroundColor;
            _textColorText = display.TextColor;
            _accentColorText = display.AccentColor;
            OnPropertyChanged(string.Empty);
        }
    }

    public bool IsPeriodScope => SelectedScope?.Period is not null;

    public string ScopeHint => IsPeriodScope
        ? "正在编辑该时间段的独立外观（例如为「早晨」设置更大的字体）"
        : "正在编辑全局外观，所有未单独设置外观的时间段都会使用这里的设置";

    private ReminderDisplaySettings CurrentDisplay
    {
        get
        {
            var period = SelectedScope?.Period;
            if (period is null)
            {
                return Data.Settings.Display;
            }

            return period.DisplayOverride ?? Data.Settings.Display;
        }
    }

    private ReminderDisplaySettings EditableDisplay
    {
        get
        {
            var period = SelectedScope?.Period;
            if (period is null)
            {
                return Data.Settings.Display;
            }

            period.DisplayOverride ??= Data.Settings.Display.Clone();
            return period.DisplayOverride;
        }
    }

    public double TitleFontSize
    {
        get => CurrentDisplay.TitleFontSize;
        set
        {
            EditableDisplay.TitleFontSize = Math.Clamp(value, 20, 72);
            Save();
            OnPropertyChanged();
        }
    }

    public double TaskFontSize
    {
        get => CurrentDisplay.TaskFontSize;
        set
        {
            EditableDisplay.TaskFontSize = Math.Clamp(value, 18, 64);
            Save();
            OnPropertyChanged();
        }
    }

    public double PersonFontSize
    {
        get => CurrentDisplay.PersonFontSize;
        set
        {
            EditableDisplay.PersonFontSize = Math.Clamp(value, 20, 72);
            Save();
            OnPropertyChanged();
        }
    }

    public string BackgroundText
    {
        get => _backgroundText;
        set
        {
            if (SetProperty(ref _backgroundText, value))
            {
                if (TrySetColor(value, (d, v) => d.BackgroundColor = v))
                {
                    Save();
                }
            }
        }
    }

    public string TextColorText
    {
        get => _textColorText;
        set
        {
            if (SetProperty(ref _textColorText, value))
            {
                if (TrySetColor(value, (d, v) => d.TextColor = v))
                {
                    Save();
                }
            }
        }
    }

    public string AccentColorText
    {
        get => _accentColorText;
        set
        {
            if (SetProperty(ref _accentColorText, value))
            {
                if (TrySetColor(value, (d, v) => d.AccentColor = v))
                {
                    Save();
                }
            }
        }
    }

    public bool FullScreen
    {
        get => CurrentDisplay.FullScreen;
        set
        {
            EditableDisplay.FullScreen = value;
            Save();
            OnPropertyChanged();
        }
    }

    public bool WindowedMode
    {
        get => !FullScreen;
        set => FullScreen = !value;
    }

    public bool AlwaysOnTop
    {
        get => CurrentDisplay.AlwaysOnTop;
        set
        {
            EditableDisplay.AlwaysOnTop = value;
            Save();
            OnPropertyChanged();
        }
    }

    public bool ShowMinimizeButton
    {
        get => CurrentDisplay.ShowMinimizeButton;
        set
        {
            EditableDisplay.ShowMinimizeButton = value;
            Save();
            OnPropertyChanged();
        }
    }

    public bool ShowClock
    {
        get => CurrentDisplay.ShowClock;
        set
        {
            EditableDisplay.ShowClock = value;
            Save();
            OnPropertyChanged();
        }
    }

    public double Opacity
    {
        get => Math.Round(CurrentDisplay.Opacity * 100);
        set
        {
            EditableDisplay.Opacity = Math.Clamp(value / 100.0, 0.6, 1.0);
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(OpacityText));
        }
    }

    public string OpacityText => $"{Opacity:0}%";

    public ICommand PreviewCommand { get; }

    public ICommand BiggerTitleCommand { get; }

    public ICommand SmallerTitleCommand { get; }

    public ICommand BiggerTaskCommand { get; }

    public ICommand SmallerTaskCommand { get; }

    public ICommand BiggerPersonCommand { get; }

    public ICommand SmallerPersonCommand { get; }

    public ICommand ApplyLightThemeCommand { get; }

    public ICommand ApplyBlueThemeCommand { get; }

    public ICommand ApplyDarkThemeCommand { get; }

    public ICommand ApplyGreenThemeCommand { get; }

    public ICommand ResetOverrideCommand { get; }

    public override void Refresh()
    {
        // 数据被外部修改（如导入）后，重新读取显示
        OnPropertyChanged(string.Empty);
    }

    public override void OnNavigatedTo()
    {
        BuildScopes();
        Refresh();
    }

    private void BuildScopes()
    {
        var previousPeriodId = SelectedScope?.Period?.Id;
        Scopes.Clear();
        Scopes.Add(new ScopeOption("全局默认外观", null));
        foreach (var period in Data.Periods.OrderBy(p => p.SortOrder))
        {
            Scopes.Add(new ScopeOption($"时间段外观：{period.Name}", period));
        }

        var match = Scopes.FirstOrDefault(s => s.Period?.Id == previousPeriodId) ?? Scopes[0];
        _selectedScope = match;
        OnPropertyChanged(nameof(SelectedScope));
        OnPropertyChanged(nameof(IsPeriodScope));
        OnPropertyChanged(nameof(ScopeHint));
        _backgroundText = CurrentDisplay.BackgroundColor;
        _textColorText = CurrentDisplay.TextColor;
        _accentColorText = CurrentDisplay.AccentColor;
        OnPropertyChanged(string.Empty);
    }

    private bool TrySetColor(string value, Action<ReminderDisplaySettings, string> apply)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return false;
        }

        if (!text.StartsWith('#'))
        {
            text = "#" + text;
        }

        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(text);
            apply(EditableDisplay, $"#{color.R:X2}{color.G:X2}{color.B:X2}");
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void ApplyTheme(string background, string text, string accent)
    {
        var display = EditableDisplay;
        display.BackgroundColor = background;
        display.TextColor = text;
        display.AccentColor = accent;
        _backgroundText = background;
        _textColorText = text;
        _accentColorText = accent;
        Save();
        OnPropertyChanged(string.Empty);
    }

    private void ResetOverride()
    {
        var period = SelectedScope?.Period;
        if (period is null)
        {
            if (!Dialogs.Confirm("恢复默认外观", "确定要把全局外观恢复为默认的浅色大字体吗？", "恢复默认", "取消"))
            {
                return;
            }

            Data.Settings.Display = new ReminderDisplaySettings();
        }
        else
        {
            if (period.DisplayOverride is null)
            {
                Dialogs.Alert("无需恢复", "该时间段当前使用的是全局外观。");
                return;
            }

            if (!Dialogs.Confirm("恢复全局外观", $"确定要删除时间段「{period.Name}」的独立外观设置，改为使用全局外观吗？", "恢复", "取消"))
            {
                return;
            }

            period.DisplayOverride = null;
        }

        Save();
        BuildScopes();
    }

    private void Preview()
    {
        var now = DateTime.Now;
        var occurrences = ReminderTime.GetActiveOccurrences(Data, now);
        if (occurrences.Count == 0)
        {
            var today = DateOnly.FromDateTime(now);
            var period = Data.EnabledPeriods.OrderBy(p => p.Start).FirstOrDefault();
            if (period is null)
            {
                Dialogs.Alert("暂时无法预览", "还没有启用的提醒时间段。");
                return;
            }

            occurrences = new List<PeriodOccurrence> { new(period, today) };
        }

        ((App)System.Windows.Application.Current).ShowReminderPreview(occurrences);
    }
}
