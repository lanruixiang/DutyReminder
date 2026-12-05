using System.Collections.ObjectModel;
using System.Windows.Input;
using DutyReminder.App.Mvvm;
using DutyReminder.App.Services;
using DutyReminder.Core.Models;

namespace DutyReminder.App.ViewModels;

/// <summary>提醒音效设置。</summary>
public sealed class SoundViewModel : PageViewModelBase
{
    private readonly AudioService _audio;
    private ScopeOption? _selectedScope;
    private string _filePath = string.Empty;
    private string _statusText = string.Empty;

    public SoundViewModel(AppState state, IDialogService dialogs, AudioService audio) : base(state, dialogs)
    {
        _audio = audio;
        BrowseCommand = new RelayCommand(Browse);
        UseDefaultCommand = new RelayCommand(UseDefault);
        TestCommand = new RelayCommand(Test);
        StopCommand = new RelayCommand(() => _audio.Stop());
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

            _filePath = CurrentSound.FilePath ?? string.Empty;
            OnPropertyChanged(string.Empty);
        }
    }

    public bool IsPeriodScope => SelectedScope?.Period is not null;

    public string ScopeHint => IsPeriodScope
        ? "正在编辑该时间段的独立音效设置"
        : "正在编辑全局音效设置，未单独设置的时间段都会使用这里的设置";

    private SoundSettings CurrentSound => SelectedScope?.Period?.SoundOverride ?? Data.Settings.Sound;

    private SoundSettings EditableSound
    {
        get
        {
            var period = SelectedScope?.Period;
            if (period is null)
            {
                return Data.Settings.Sound;
            }

            period.SoundOverride ??= Data.Settings.Sound.Clone();
            return period.SoundOverride;
        }
    }

    public bool Enabled
    {
        get => CurrentSound.Enabled;
        set
        {
            EditableSound.Enabled = value;
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public string FilePath
    {
        get => _filePath;
        set
        {
            if (SetProperty(ref _filePath, value))
            {
                EditableSound.FilePath = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                Save();
                UpdateStatus();
            }
        }
    }

    public double Volume
    {
        get => Math.Round(CurrentSound.Volume * 100);
        set
        {
            EditableSound.Volume = Math.Clamp(value / 100.0, 0, 1);
            _audio.SetVolume(EditableSound.Volume);
            Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumeText));
        }
    }

    public string VolumeText => $"{Volume:0}%";

    public bool PlayOnce
    {
        get => CurrentSound.PlayMode == SoundPlayMode.Once;
        set
        {
            if (value)
            {
                EditableSound.PlayMode = SoundPlayMode.Once;
                Save();
                OnPropertyChanged();
                OnPropertyChanged(nameof(PlayLoop));
                OnPropertyChanged(nameof(ShowLoopInterval));
            }
        }
    }

    public bool PlayLoop
    {
        get => CurrentSound.PlayMode == SoundPlayMode.Loop;
        set
        {
            if (value)
            {
                EditableSound.PlayMode = SoundPlayMode.Loop;
                Save();
                OnPropertyChanged();
                OnPropertyChanged(nameof(PlayOnce));
                OnPropertyChanged(nameof(ShowLoopInterval));
            }
        }
    }

    public bool ShowLoopInterval => PlayLoop;

    public double LoopIntervalSeconds
    {
        get => CurrentSound.LoopIntervalSeconds;
        set
        {
            EditableSound.LoopIntervalSeconds = Math.Clamp((int)value, 0, 120);
            Save();
            OnPropertyChanged();
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string SupportedFormats => AudioService.SupportedFormatsHint;

    public ICommand BrowseCommand { get; }

    public ICommand UseDefaultCommand { get; }

    public ICommand TestCommand { get; }

    public ICommand StopCommand { get; }

    public override void Refresh()
    {
        _filePath = CurrentSound.FilePath ?? string.Empty;
        OnPropertyChanged(string.Empty);
        UpdateStatus();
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
        Scopes.Add(new ScopeOption("全局默认音效", null));
        foreach (var period in Data.Periods.OrderBy(p => p.SortOrder))
        {
            Scopes.Add(new ScopeOption($"时间段音效：{period.Name}", period));
        }

        _selectedScope = Scopes.FirstOrDefault(s => s.Period?.Id == previousPeriodId) ?? Scopes[0];
        OnPropertyChanged(nameof(SelectedScope));
        _filePath = CurrentSound.FilePath ?? string.Empty;
        OnPropertyChanged(string.Empty);
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var sound = CurrentSound;
        if (!sound.Enabled)
        {
            StatusText = "音效已关闭，提醒时不会播放声音。";
            return;
        }

        var defaultFile = State.Paths.DefaultSoundFile;
        if (!string.IsNullOrWhiteSpace(sound.FilePath))
        {
            StatusText = File.Exists(sound.FilePath)
                ? "使用自定义音效：" + sound.FilePath
                : "自定义音效文件不存在，将自动使用默认提示音。";
            return;
        }

        StatusText = File.Exists(defaultFile)
            ? "使用程序自带的默认提示音。"
            : "未找到默认提示音文件，将使用 Windows 系统提示音。";
    }

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择提醒音效",
            Filter = "音频文件 (*.wav;*.mp3;*.wma;*.m4a;*.aac)|*.wav;*.mp3;*.wma;*.m4a;*.aac|所有文件 (*.*)|*.*",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (!AudioService.IsSupportedFile(dialog.FileName))
        {
            Dialogs.Alert("不支持的格式", $"{AudioService.SupportedFormatsHint}。\n请选择其他文件。");
            return;
        }

        FilePath = dialog.FileName;
        Test();
    }

    private void UseDefault()
    {
        FilePath = string.Empty;
        Dialogs.Alert("已恢复默认音效", "提醒时将使用程序自带的提示音。");
    }

    private void Test()
    {
        var sound = CurrentSound;
        if (!sound.Enabled)
        {
            Dialogs.Alert("音效已关闭", "请先勾选「开启提醒音效」再试听。");
            return;
        }

        _audio.Play(sound, State.Paths.DefaultSoundFile, loop: false);
    }
}
