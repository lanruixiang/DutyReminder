namespace DutyReminder.Infrastructure.Storage;

/// <summary>
/// 程序使用的目录结构。正式运行时数据一律写入当前用户的 LocalAppData，
/// 不写入 Program Files 等无写权限目录。
/// </summary>
public sealed class AppPaths
{
    public const string AppFolderName = "DutyReminder";
    public const string DataDirectoryEnvironmentVariable = "DUTYREMINDER_DATA_DIR";

    public AppPaths(string? rootDirectory = null)
    {
        var overrideDir = rootDirectory
                          ?? Environment.GetEnvironmentVariable(DataDirectoryEnvironmentVariable);
        RootDirectory = string.IsNullOrWhiteSpace(overrideDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName)
            : overrideDir;

        DataFile = Path.Combine(RootDirectory, "data.json");
        BackupDirectory = Path.Combine(RootDirectory, "backups");
        LogDirectory = Path.Combine(RootDirectory, "logs");
    }

    public string RootDirectory { get; }

    public string DataFile { get; }

    public string BackupDirectory { get; }

    public string LogDirectory { get; }

    public string DefaultSoundFile => Path.Combine(AppContext.BaseDirectory, "Assets", "default.wav");

    /// <summary>创建所有需要的目录（可重复调用）。</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(BackupDirectory);
        Directory.CreateDirectory(LogDirectory);
    }
}
