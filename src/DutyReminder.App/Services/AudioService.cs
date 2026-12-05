using System.Windows.Media;
using System.Windows.Threading;
using DutyReminder.Core.Models;
using Microsoft.Extensions.Logging;

namespace DutyReminder.App.Services;

/// <summary>
/// 提醒音效播放：使用 WPF MediaPlayer 异步播放，不阻塞 UI 线程。
/// 音频文件缺失或损坏时自动降级为系统提示音，不会导致程序崩溃。
/// </summary>
public sealed class AudioService : IDisposable
{
    private static readonly string[] SupportedExtensions = { ".wav", ".mp3", ".wma", ".m4a", ".aac" };

    private readonly MediaPlayer _player = new();
    private readonly ILogger<AudioService> _logger;
    private readonly DispatcherTimer _loopTimer;
    private bool _loop;
    private int _loopIntervalSeconds;
    private bool _playing;
    private bool _failed;
    private double _volume = 0.7;
    private string? _currentPath;
    private bool _disposed;

    public AudioService(ILogger<AudioService> logger)
    {
        _logger = logger;
        _loopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _loopTimer.Tick += OnLoopTimerTick;
        _player.MediaEnded += OnMediaEnded;
        _player.MediaFailed += OnMediaFailed;
        _player.MediaOpened += (_, _) => _logger.LogDebug("音效开始播放：{Path}", _currentPath);
    }

    public bool IsPlaying => _playing;

    public static bool IsSupportedFile(string? path)
        => !string.IsNullOrWhiteSpace(path) &&
           SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static string SupportedFormatsHint => "支持 WAV / MP3 / WMA / M4A 格式";

    /// <summary>播放提醒音效。loop 为 true 时按设置循环播放。</summary>
    public void Play(SoundSettings settings, string? defaultSoundPath, bool loop)
    {
        if (_disposed)
        {
            return;
        }

        Stop();

        if (!settings.Enabled)
        {
            return;
        }

        _volume = Math.Clamp(settings.Volume <= 0 ? 0.7 : settings.Volume, 0, 1);
        _loop = loop && settings.PlayMode == SoundPlayMode.Loop;
        _loopIntervalSeconds = Math.Max(0, settings.LoopIntervalSeconds);
        _failed = false;

        var path = ResolvePath(settings, defaultSoundPath);
        if (path is null)
        {
            _logger.LogWarning("未找到可用的提示音文件，已改为系统提示音");
            PlaySystemFallback();
            return;
        }

        try
        {
            _currentPath = path;
            _player.Close();
            _player.Open(new Uri(path, UriKind.Absolute));
            _player.Volume = _volume;
            _player.Position = TimeSpan.Zero;
            _player.Play();
            _playing = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "播放音效失败：{Path}", path);
            PlaySystemFallback();
        }
    }

    public void SetVolume(double volume)
    {
        _volume = Math.Clamp(volume, 0, 1);
        if (_playing)
        {
            try
            {
                _player.Volume = _volume;
            }
            catch (Exception)
            {
                // 忽略
            }
        }
    }

    public void Stop()
    {
        _loopTimer.Stop();
        _loop = false;
        if (!_playing && _player.Source is null)
        {
            return;
        }

        try
        {
            _player.Stop();
            _player.Close();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "停止音效时出错");
        }

        _playing = false;
    }

    private string? ResolvePath(SoundSettings settings, string? defaultSoundPath)
    {
        if (!string.IsNullOrWhiteSpace(settings.FilePath) &&
            File.Exists(settings.FilePath) &&
            IsSupportedFile(settings.FilePath))
        {
            return Path.GetFullPath(settings.FilePath);
        }

        if (!string.IsNullOrWhiteSpace(settings.FilePath) && !File.Exists(settings.FilePath))
        {
            _logger.LogWarning("自定义音效文件不存在：{Path}，将使用默认提示音", settings.FilePath);
        }

        if (!string.IsNullOrWhiteSpace(defaultSoundPath) && File.Exists(defaultSoundPath))
        {
            return Path.GetFullPath(defaultSoundPath);
        }

        return null;
    }

    private void PlaySystemFallback()
    {
        try
        {
            System.Media.SystemSounds.Exclamation.Play();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "系统提示音播放失败");
        }
    }

    private void OnMediaEnded(object? sender, EventArgs e)
    {
        if (!_loop || _disposed)
        {
            _playing = false;
            return;
        }

        if (_loopIntervalSeconds <= 0)
        {
            RestartNow();
            return;
        }

        _loopTimer.Interval = TimeSpan.FromSeconds(_loopIntervalSeconds);
        _loopTimer.Start();
    }

    private void OnLoopTimerTick(object? sender, EventArgs e)
    {
        _loopTimer.Stop();
        if (!_loop || _disposed)
        {
            return;
        }

        RestartNow();
    }

    private void RestartNow()
    {
        try
        {
            _player.Position = TimeSpan.Zero;
            _player.Play();
            _playing = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "循环播放音效失败");
            _playing = false;
            _loop = false;
        }
    }

    private void OnMediaFailed(object? sender, ExceptionEventArgs e)
    {
        _playing = false;
        if (_failed)
        {
            return;
        }

        _failed = true;
        _logger.LogWarning(e.ErrorException, "音效播放失败：{Path}", _currentPath);
        PlaySystemFallback();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _loopTimer.Stop();
        try
        {
            _player.Close();
        }
        catch (Exception)
        {
        }
    }
}
