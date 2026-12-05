namespace DutyReminder.Core.Models;

/// <summary>应用设置。</summary>
public sealed class AppSettings
{
    /// <summary>是否全局暂停提醒。</summary>
    public bool RemindersPaused { get; set; }

    /// <summary>暂停截止时间；为空表示一直暂停到手动恢复。</summary>
    public DateTimeOffset? PauseUntil { get; set; }

    /// <summary>是否已启用当前用户级开机自启动。</summary>
    public bool AutoStartEnabled { get; set; }

    /// <summary>是否默认跳过周末（周末不需要值日）。</summary>
    public bool SkipWeekends { get; set; } = true;

    /// <summary>关闭主窗口时是否隐藏到托盘（默认 true）。</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>日志保留天数。</summary>
    public int LogRetentionDays { get; set; } = 30;

    /// <summary>是否已经显示过首次启动引导。</summary>
    public bool WelcomeShown { get; set; }

    /// <summary>提醒窗口外观设置（全局）。</summary>
    public ReminderDisplaySettings Display { get; set; } = new();

    /// <summary>音效设置（全局）。</summary>
    public SoundSettings Sound { get; set; } = new();
}

/// <summary>提醒窗口外观设置。</summary>
public sealed class ReminderDisplaySettings
{
    /// <summary>标题字体大小。</summary>
    public double TitleFontSize { get; set; } = 34;

    /// <summary>任务名称字体大小。</summary>
    public double TaskFontSize { get; set; } = 30;

    /// <summary>值日生姓名字体大小。</summary>
    public double PersonFontSize { get; set; } = 36;

    public string BackgroundColor { get; set; } = "#FFFDF6EC";

    public string TextColor { get; set; } = "#FF1F2937";

    public string AccentColor { get; set; } = "#FFEA580C";

    /// <summary>是否使用全屏模式；false 表示普通窗口模式。</summary>
    public bool FullScreen { get; set; } = true;

    /// <summary>是否置顶显示。</summary>
    public bool AlwaysOnTop { get; set; } = true;

    /// <summary>窗口不透明度（0.5 - 1.0）。</summary>
    public double Opacity { get; set; } = 1.0;

    /// <summary>是否显示最小化按钮。</summary>
    public bool ShowMinimizeButton { get; set; } = true;

    /// <summary>是否显示当前日期时间。</summary>
    public bool ShowClock { get; set; } = true;

    public ReminderDisplaySettings Clone() => (ReminderDisplaySettings)MemberwiseClone();

    public void CopyFrom(ReminderDisplaySettings other)
    {
        TitleFontSize = other.TitleFontSize;
        TaskFontSize = other.TaskFontSize;
        PersonFontSize = other.PersonFontSize;
        BackgroundColor = other.BackgroundColor;
        TextColor = other.TextColor;
        AccentColor = other.AccentColor;
        FullScreen = other.FullScreen;
        AlwaysOnTop = other.AlwaysOnTop;
        Opacity = other.Opacity;
        ShowMinimizeButton = other.ShowMinimizeButton;
        ShowClock = other.ShowClock;
    }
}

/// <summary>提醒音效设置。</summary>
public sealed class SoundSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>音频文件路径；为空表示使用程序自带默认音效。</summary>
    public string? FilePath { get; set; }

    /// <summary>音量 0.0 - 1.0。</summary>
    public double Volume { get; set; } = 0.7;

    public SoundPlayMode PlayMode { get; set; } = SoundPlayMode.Once;

    /// <summary>循环播放时的间隔秒数（0 表示连续播放）。</summary>
    public int LoopIntervalSeconds { get; set; } = 0;

    public SoundSettings Clone() => (SoundSettings)MemberwiseClone();

    public void CopyFrom(SoundSettings other)
    {
        Enabled = other.Enabled;
        FilePath = other.FilePath;
        Volume = other.Volume;
        PlayMode = other.PlayMode;
        LoopIntervalSeconds = other.LoopIntervalSeconds;
    }
}
