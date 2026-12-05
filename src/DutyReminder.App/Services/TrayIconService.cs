using System.Drawing;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App.Services;

/// <summary>系统托盘图标与菜单。</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _showReminderItem;
    private readonly ToolStripMenuItem _statusItem;
    private readonly Icon _icon;
    private bool _disposed;

    public TrayIconService(ILogger<TrayIconService> logger)
    {
        _icon = LoadIcon();

        var menu = new ContextMenuStrip
        {
            Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point),
            ShowImageMargin = false,
            Padding = new Padding(0, 6, 0, 6),
            Renderer = new ToolStripProfessionalRenderer(),
        };

        _statusItem = CreateMenuItem("值日提醒助手", enabled: false);
        _statusItem.Font = new Font(menu.Font, FontStyle.Bold);
        _statusItem.ForeColor = Color.FromArgb(90, 100, 120);

        var openItem = CreateMenuItem("打开主界面");
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        _showReminderItem = CreateMenuItem("打开今日提醒");
        _showReminderItem.Click += (_, _) => ShowReminderRequested?.Invoke(this, EventArgs.Empty);

        _pauseItem = CreateMenuItem("暂停提醒");
        _pauseItem.Click += (_, _) => PauseToggleRequested?.Invoke(this, EventArgs.Empty);

        var logItem = CreateMenuItem("打开日志目录");
        logItem.Click += (_, _) => OpenLogDirectoryRequested?.Invoke(this, EventArgs.Empty);

        var exitItem = CreateMenuItem("退出程序");
        exitItem.ForeColor = Color.FromArgb(200, 40, 40);
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(openItem);
        menu.Items.Add(_showReminderItem);
        menu.Items.Add(_pauseItem);
        menu.Items.Add(logItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "值日提醒助手",
            Visible = true,
            ContextMenuStrip = menu,
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        logger.LogInformation("系统托盘图标已创建");
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? ShowReminderRequested;

    public event EventHandler? PauseToggleRequested;

    public event EventHandler? ExitRequested;

    public event EventHandler? OpenLogDirectoryRequested;

    private static ToolStripMenuItem CreateMenuItem(string text, bool enabled = true)
        => new(text)
        {
            Enabled = enabled,
            AutoSize = false,
            Width = 220,
            Height = 44,
            Padding = new Padding(18, 0, 10, 0),
            TextAlign = ContentAlignment.MiddleLeft,
        };

    public void UpdateState(bool paused, string? pauseDescription = null)
    {
        _pauseItem.Text = paused ? "恢复提醒" : "暂停提醒";
        _statusItem.Text = paused
            ? string.IsNullOrWhiteSpace(pauseDescription) ? "提醒已暂停" : pauseDescription
            : "提醒正常";
    }

    public void SetReminderAvailable(bool available)
    {
        _showReminderItem.Enabled = available;
        _showReminderItem.Text = available ? "打开今日提醒" : "当前无值日时段";
    }

    public void ShowBalloon(string title, string text)
    {
        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(3000);
        }
        catch (Exception)
        {
            // 托盘气泡提示失败不影响使用
        }
    }

    private static Icon LoadIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
            {
                var extracted = Icon.ExtractAssociatedIcon(exe);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch (Exception)
        {
        }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
