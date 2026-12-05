using Microsoft.Win32;

namespace DutyReminder.Infrastructure.Windows;

public interface IAutoStartService
{
    string ExecutablePath { get; }

    bool IsEnabled();

    bool SetEnabled(bool enabled, out string? error);
}

/// <summary>
/// 当前用户级开机自启动（HKCU\...\Run），不需要管理员权限，也不修改系统服务。
/// </summary>
public sealed class AutoStartService : IAutoStartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DutyReminder";

    public AutoStartService(string? executablePath = null)
    {
        ExecutablePath = executablePath ?? ResolveExecutablePath();
    }

    public string ExecutablePath { get; }

    public static string ResolveExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            Path.GetFileName(processPath).Equals("DutyReminder.exe", StringComparison.OrdinalIgnoreCase))
        {
            return processPath;
        }

        var baseDir = AppContext.BaseDirectory;
        var candidate = Path.Combine(baseDir, "DutyReminder.exe");
        return File.Exists(candidate) ? candidate : processPath ?? candidate;
    }

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.Contains(ExecutablePath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool SetEnabled(bool enabled, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = "无法打开注册表启动项（当前用户）。";
                return false;
            }

            if (enabled)
            {
                key.SetValue(ValueName, $"\"{ExecutablePath}\" --autostart", RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            error = "没有权限修改开机启动项：" + ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            error = "设置开机启动失败：" + ex.Message;
            return false;
        }
    }
}
