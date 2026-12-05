namespace DutyReminder.Infrastructure.Windows;

/// <summary>
/// 单实例守护：命名 Mutex 保证同一会话只有一个实例；
/// 第二个实例启动时通过命名事件通知已有实例显示主窗口，然后自行退出。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Local\DutyReminder.SingleInstance.v1";
    private const string EventName = @"Local\DutyReminder.Activate.v1";

    private readonly object _sync = new();
    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private Thread? _listener;
    private volatile bool _disposed;

    /// <summary>当另一个实例请求激活主窗口时触发（在后台线程触发）。</summary>
    public event EventHandler? ActivationRequested;

    public bool IsPrimary { get; private set; }

    /// <summary>尝试成为主实例。返回 false 表示已有实例在运行。</summary>
    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: false, MutexName, out _);
        try
        {
            IsPrimary = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // 上一个实例异常退出，接管所有权
            IsPrimary = true;
        }

        if (!IsPrimary)
        {
            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        StartListener();
        return true;
    }

    /// <summary>通知已运行的主实例显示窗口。</summary>
    public static bool SignalExistingInstance()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(EventName, out var handle))
                {
                    using (handle)
                    {
                        handle.Set();
                        return true;
                    }
                }
            }
            catch (Exception)
            {
                // 主实例可能正在退出，稍后重试
            }

            Thread.Sleep(120);
        }

        return false;
    }

    private void StartListener()
    {
        _listener = new Thread(ListenLoop)
        {
            IsBackground = true,
            Name = "DutyReminder.SingleInstanceListener",
        };
        _listener.Start();
    }

    private void ListenLoop()
    {
        while (!_disposed)
        {
            try
            {
                if (_activateEvent?.WaitOne(500) == true && !_disposed)
                {
                    ActivationRequested?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception)
            {
                Thread.Sleep(200);
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        try
        {
            _activateEvent?.Set();
        }
        catch (Exception)
        {
        }

        try
        {
            _listener?.Join(800);
        }
        catch (Exception)
        {
        }

        _activateEvent?.Dispose();
        _activateEvent = null;

        if (_mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }

            _mutex.Dispose();
            _mutex = null;
        }
    }
}
