using System.Text;
using System.Text.Json;
using DutyReminder.Core.Models;
using DutyReminder.Core.Services;

namespace DutyReminder.Infrastructure.Storage;

public sealed class LoadResult
{
    public required AppData Data { get; init; }

    /// <summary>是否从备份或损坏恢复。</summary>
    public bool Recovered { get; init; }

    public bool IsFirstRun { get; init; }

    /// <summary>需要提示给用户的说明（数据损坏、版本不兼容等）。</summary>
    public string? Message { get; init; }

    public string? CorruptFileBackup { get; init; }
}

/// <summary>数据文件版本高于当前程序支持版本时抛出。</summary>
public sealed class DataVersionException : Exception
{
    public DataVersionException(string message) : base(message)
    {
    }
}

/// <summary>
/// JSON 数据存储：原子写入、自动备份、损坏恢复、版本迁移。
/// </summary>
public sealed class JsonDataStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    public JsonDataStore(AppPaths paths)
    {
        Paths = paths ?? throw new ArgumentNullException(nameof(paths));
        Paths.EnsureCreated();
    }

    public AppPaths Paths { get; }

    public string FilePath => Paths.DataFile;

    public string BakFilePath => Path.Combine(Paths.RootDirectory, "data.bak.json");

    public LoadResult Load()
    {
        Paths.EnsureCreated();

        if (!File.Exists(FilePath))
        {
            var fresh = DefaultDataFactory.CreateDefault();
            var json = JsonConfig.Serialize(fresh);
            File.WriteAllText(FilePath, json, Utf8NoBom);
            return new LoadResult { Data = fresh, IsFirstRun = true };
        }

        string? failure = null;
        try
        {
            var text = File.ReadAllText(FilePath, Encoding.UTF8);
            var data = JsonConfig.Deserialize<AppData>(text);
            if (data is not null)
            {
                if (data.SchemaVersion > AppData.CurrentSchemaVersion)
                {
                    return HandleTooNewVersion(data.SchemaVersion);
                }

                Normalize(data);
                if (data.SchemaVersion < AppData.CurrentSchemaVersion)
                {
                    data.SchemaVersion = AppData.CurrentSchemaVersion;
                    data.LastModifiedUtc = DateTime.UtcNow;
                    TryWriteRaw(JsonConfig.Serialize(data));
                }

                return new LoadResult { Data = data };
            }

            failure = "数据文件内容为空。";
        }
        catch (JsonException ex)
        {
            failure = "数据文件格式损坏：" + ex.Message;
        }
        catch (IOException ex)
        {
            failure = "无法读取数据文件：" + ex.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            failure = "没有权限读取数据文件：" + ex.Message;
        }

        // 数据损坏：保留原文件，尝试 .bak 备份
        var corruptBackup = MoveCorruptFile();
        var message = new StringBuilder();
        message.AppendLine(failure);
        message.AppendLine("原文件已保留为：" + corruptBackup);

        if (File.Exists(BakFilePath))
        {
            try
            {
                var bakText = File.ReadAllText(BakFilePath, Encoding.UTF8);
                var bakData = JsonConfig.Deserialize<AppData>(bakText);
                if (bakData is not null)
                {
                    Normalize(bakData);
                    message.AppendLine("已从上次保存的备份 data.bak.json 恢复数据。");
                    return new LoadResult
                    {
                        Data = bakData,
                        Recovered = true,
                        Message = message.ToString(),
                        CorruptFileBackup = corruptBackup,
                    };
                }
            }
            catch (Exception)
            {
                // 备份也无法读取，继续使用默认数据
            }
        }

        var fallback = DefaultDataFactory.CreateDefault();
        message.AppendLine("未能恢复原数据，已使用默认配置重新开始。");
        TryWriteRaw(JsonConfig.Serialize(fallback));
        return new LoadResult
        {
            Data = fallback,
            Recovered = true,
            Message = message.ToString(),
            CorruptFileBackup = corruptBackup,
        };
    }

    private LoadResult HandleTooNewVersion(int version)
    {
        // 不破坏旧数据：把文件改名保留，然后以默认配置运行
        var target = Path.Combine(Paths.BackupDirectory,
            $"data.version{version}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            File.Move(FilePath, target, overwrite: true);
        }
        catch (IOException)
        {
            // 移动失败时继续使用内存数据
        }

        var fresh = DefaultDataFactory.CreateDefault();
        TryWriteRaw(JsonConfig.Serialize(fresh));
        return new LoadResult
        {
            Data = fresh,
            Recovered = true,
            Message = $"数据文件版本（{version}）高于当前程序支持的版本（{AppData.CurrentSchemaVersion}）。" +
                      $"原文件已保留为 {target}，程序已使用默认配置启动，请升级程序后恢复该文件。",
            CorruptFileBackup = target,
        };
    }

    private string MoveCorruptFile()
    {
        var target = Path.Combine(Paths.BackupDirectory, $"data.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            if (File.Exists(FilePath))
            {
                File.Move(FilePath, target, overwrite: true);
            }
        }
        catch (Exception)
        {
            return FilePath;
        }

        return target;
    }

    /// <summary>序列化必须在调用线程完成（通常是 UI 线程），这里只负责安全写盘。</summary>
    public async Task SaveRawAsync(string json, CancellationToken cancellationToken = default)
    {
        await _saveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureDailyBackupAsync(cancellationToken).ConfigureAwait(false);
            WriteRawAtomic(json);
        }
        finally
        {
            _saveLock.Release();
        }
    }

    public async Task SaveAsync(AppData data, CancellationToken cancellationToken = default)
    {
        data.LastModifiedUtc = DateTime.UtcNow;
        var json = JsonConfig.Serialize(data);
        await SaveRawAsync(json, cancellationToken).ConfigureAwait(false);
    }

    private void TryWriteRaw(string json)
    {
        try
        {
            WriteRawAtomic(json);
        }
        catch (Exception)
        {
            // 启动阶段的自动修正写盘失败不应阻止程序运行
        }
    }

    private void WriteRawAtomic(string json)
    {
        var tempFile = FilePath + ".tmp";
        File.WriteAllText(tempFile, json, Utf8NoBom);

        if (File.Exists(FilePath))
        {
            try
            {
                File.Replace(tempFile, FilePath, BakFilePath, ignoreMetadataErrors: true);
                return;
            }
            catch (IOException)
            {
                // 某些文件系统不支持 Replace，退化为覆盖写入
            }
            catch (PlatformNotSupportedException)
            {
            }

            File.Copy(tempFile, FilePath, overwrite: true);
            try
            {
                File.Delete(tempFile);
            }
            catch (IOException)
            {
            }

            return;
        }

        File.Move(tempFile, FilePath);
    }

    /// <summary>每天首次保存时保留一份带日期的备份，最多保留 60 份。</summary>
    private async Task EnsureDailyBackupAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return;
            }

            var daily = Path.Combine(Paths.BackupDirectory, $"data-{DateTime.Now:yyyyMMdd}.json");
            if (File.Exists(daily))
            {
                return;
            }

            await using var source = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            await using var target = new FileStream(daily, FileMode.Create, FileAccess.Write, FileShare.Read);
            await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);

            PruneOldBackups();
        }
        catch (Exception)
        {
            // 备份失败不影响主数据保存
        }
    }

    /// <summary>手动创建一次备份，返回备份文件路径。</summary>
    public async Task<string?> BackupNowAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        var target = Path.Combine(Paths.BackupDirectory, $"manual-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        await using var source = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        await using var dest = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.Read);
        await source.CopyToAsync(dest, cancellationToken).ConfigureAwait(false);
        return target;
    }

    public IReadOnlyList<FileInfo> ListBackups()
    {
        if (!Directory.Exists(Paths.BackupDirectory))
        {
            return Array.Empty<FileInfo>();
        }

        return new DirectoryInfo(Paths.BackupDirectory)
            .GetFiles("*.json")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();
    }

    /// <summary>从备份文件读取数据（不修改当前数据文件）。</summary>
    public AppData? ReadFromFile(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8);
        var data = JsonConfig.Deserialize<AppData>(text);
        if (data is null)
        {
            return null;
        }

        Normalize(data);
        return data;
    }

    private void PruneOldBackups(int keep = 60)
    {
        try
        {
            var files = new DirectoryInfo(Paths.BackupDirectory)
                .GetFiles("data-*.json")
                .OrderByDescending(f => f.Name)
                .Skip(keep)
                .ToList();
            foreach (var file in files)
            {
                file.Delete();
            }
        }
        catch (Exception)
        {
            // 忽略清理失败
        }
    }

    /// <summary>修复反序列化后可能出现的空集合、重复 Id 等结构问题。</summary>
    public static void Normalize(AppData data)
    {
        data.Settings ??= new AppSettings();
        data.Settings.Display ??= new ReminderDisplaySettings();
        data.Settings.Sound ??= new SoundSettings();

        if (data.People is null)
        {
            data.People = new();
        }

        if (data.Tasks is null)
        {
            data.Tasks = new();
        }

        if (data.Periods is null)
        {
            data.Periods = new();
        }

        if (data.Rules is null)
        {
            data.Rules = new();
        }

        if (data.SpecialDates is null)
        {
            data.SpecialDates = new();
        }

        if (data.DateOverrides is null)
        {
            data.DateOverrides = new();
        }

        if (data.Completions is null)
        {
            data.Completions = new();
        }

        var personIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var person in data.People)
        {
            if (string.IsNullOrWhiteSpace(person.Id) || !personIds.Add(person.Id))
            {
                person.Id = Guid.NewGuid().ToString("N");
                personIds.Add(person.Id);
            }

            person.Name = person.Name?.Trim() ?? string.Empty;
        }

        foreach (var task in data.Tasks)
        {
            if (string.IsNullOrWhiteSpace(task.Id))
            {
                task.Id = Guid.NewGuid().ToString("N");
            }

            task.AssigneeIds ??= new();
            task.PeriodId ??= string.Empty;
        }

        foreach (var period in data.Periods)
        {
            if (string.IsNullOrWhiteSpace(period.Id))
            {
                period.Id = Guid.NewGuid().ToString("N");
            }

            period.Days ??= new();
            period.ExtraDates ??= new();
        }

        foreach (var rule in data.Rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Id))
            {
                rule.Id = Guid.NewGuid().ToString("N");
            }

            rule.Weekly ??= new();
            rule.RotationGroups ??= new();
            rule.FixedDates ??= new();
            if (rule.IntervalDays < 1)
            {
                rule.IntervalDays = 1;
            }

            foreach (var group in rule.RotationGroups)
            {
                group.PersonIds ??= new();
            }

            foreach (var entry in rule.Weekly)
            {
                entry.PersonIds ??= new();
            }

            foreach (var entry in rule.FixedDates)
            {
                entry.PersonIds ??= new();
            }
        }

        foreach (var special in data.SpecialDates)
        {
            if (string.IsNullOrWhiteSpace(special.Id))
            {
                special.Id = Guid.NewGuid().ToString("N");
            }

            special.PersonIds ??= new();
        }

        foreach (var over in data.DateOverrides)
        {
            if (string.IsNullOrWhiteSpace(over.Id))
            {
                over.Id = Guid.NewGuid().ToString("N");
            }

            over.AddPersonIds ??= new();
            over.RemovePersonIds ??= new();
            over.DisabledTaskIds ??= new();
            over.ExtraTasks ??= new();
            over.FullTasks ??= new();
            foreach (var task in over.ExtraTasks.Concat(over.FullTasks))
            {
                if (string.IsNullOrWhiteSpace(task.Id))
                {
                    task.Id = Guid.NewGuid().ToString("N");
                }

                task.PersonIds ??= new();
            }
        }

        var seenCompletionIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = data.Completions.Count - 1; i >= 0; i--)
        {
            var record = data.Completions[i];
            if (string.IsNullOrWhiteSpace(record.Id))
            {
                record.Id = CompletionRecord.BuildId(record.Date, record.PeriodId, record.TaskId, record.PersonId);
            }

            if (!seenCompletionIds.Add(record.Id))
            {
                data.Completions.RemoveAt(i);
            }
        }
    }
}
