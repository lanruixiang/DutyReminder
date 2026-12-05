using System.Text;
using Microsoft.Extensions.Logging;

namespace DutyReminder.Infrastructure.Logging;

public sealed class FileLoggerOptions
{
    public LogLevel MinimumLevel { get; set; } = LogLevel.Information;

    public int RetentionDays { get; set; } = 30;

    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;
}

/// <summary>
/// 简单的滚动文件日志：按天生成文件，超过大小自动换新文件，并清理过期日志。
/// 不引入第三方日志框架，降低部署复杂度。
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly object _sync = new();
    private readonly FileLoggerOptions _options;
    private string _currentDate = string.Empty;
    private long _currentSize;

    public FileLoggerProvider(string logDirectory, FileLoggerOptions? options = null)
    {
        LogDirectory = logDirectory ?? throw new ArgumentNullException(nameof(logDirectory));
        _options = options ?? new FileLoggerOptions();
        Directory.CreateDirectory(LogDirectory);
        CleanupOldFiles();
        RefreshCurrentFileState();
    }

    public string LogDirectory { get; }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        if (level < _options.MinimumLevel)
        {
            return;
        }

        var line = new StringBuilder();
        line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        line.Append(" [");
        line.Append(LevelText(level));
        line.Append("] [");
        line.Append(category);
        line.Append("] ");
        line.Append(message);
        if (exception is not null)
        {
            line.AppendLine();
            line.Append(exception);
        }

        line.AppendLine();

        lock (_sync)
        {
            try
            {
                var file = EnsureWritableFile(line.Length);
                File.AppendAllText(file, line.ToString(), Utf8NoBom);
                _currentSize += line.Length;
            }
            catch (Exception)
            {
                // 日志失败不能影响程序运行
            }
        }
    }

    private string EnsureWritableFile(int incomingLength)
    {
        var today = DateTime.Now.ToString("yyyyMMdd");
        if (today != _currentDate)
        {
            _currentDate = today;
            _currentSize = 0;
        }

        var file = Path.Combine(LogDirectory, $"app-{today}.log");
        var size = File.Exists(file) ? new FileInfo(file).Length : 0;
        if (size + incomingLength > _options.MaxFileSizeBytes)
        {
            var rolled = Path.Combine(LogDirectory, $"app-{today}-{DateTime.Now:HHmmss}.log");
            if (File.Exists(file))
            {
                try
                {
                    File.Move(file, rolled, overwrite: true);
                }
                catch (IOException)
                {
                }
            }

            _currentSize = 0;
        }

        return file;
    }

    private void RefreshCurrentFileState()
    {
        _currentDate = DateTime.Now.ToString("yyyyMMdd");
        var file = Path.Combine(LogDirectory, $"app-{_currentDate}.log");
        _currentSize = File.Exists(file) ? new FileInfo(file).Length : 0;
    }

    private void CleanupOldFiles()
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-Math.Max(1, _options.RetentionDays));
            foreach (var file in Directory.GetFiles(LogDirectory, "app-*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception)
        {
            // 忽略清理失败
        }
    }

    private static string LevelText(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "???",
    };

    public void Dispose()
    {
    }

    private sealed class FileLogger : ILogger
    {
        private readonly FileLoggerProvider _provider;
        private readonly string _category;

        public FileLogger(FileLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= _provider._options.MinimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            _provider.Write(logLevel, _category, message, exception);
        }
    }
}
