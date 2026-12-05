using DutyReminder.Core.Models;
using DutyReminder.Core.Scheduling;
using DutyReminder.Infrastructure.Logging;
using DutyReminder.Infrastructure.Services;
using DutyReminder.Infrastructure.Storage;
using Microsoft.Extensions.Logging;
using Xunit;

namespace DutyReminder.Infrastructure.Tests;

public sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DutyReminderTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception)
        {
        }
    }
}

public class JsonDataStoreTests
{
    [Fact]
    public void FirstRun_CreatesDefaultData()
    {
        using var temp = new TempDir();
        var store = new JsonDataStore(new AppPaths(temp.Path));

        var result = store.Load();

        Assert.True(result.IsFirstRun);
        Assert.NotEmpty(result.Data.Periods);
        Assert.NotEmpty(result.Data.Tasks);
        Assert.True(File.Exists(store.FilePath));
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsAllData()
    {
        using var temp = new TempDir();
        var store = new JsonDataStore(new AppPaths(temp.Path));
        var data = store.Load().Data;

        var person = new DutyPerson { Name = "张三", Note = "组长" };
        data.People.Add(person);

        var period = data.Periods[0];
        data.Rules.Add(new DutyRule
        {
            Name = "固定星期",
            Type = DutyRuleType.Weekly,
            PeriodId = period.Id,
            Weekly = { new WeeklyAssignment { DayOfWeek = DayOfWeek.Monday, PersonIds = { person.Id } } },
        });

        data.SpecialDates.Add(new SpecialDate
        {
            Name = "国庆节",
            Kind = SpecialDateKind.NoDuty,
            StartDate = new DateOnly(2026, 10, 1),
            EndDate = new DateOnly(2026, 10, 7),
        });

        data.DateOverrides.Add(new DateOverride
        {
            Date = new DateOnly(2026, 10, 8),
            Kind = DateOverrideKind.FullOverride,
            FullTasks = { new OverrideTask { Name = "大扫除", PersonIds = { person.Id } } },
        });

        var completions = new CompletionService(data);
        completions.Complete(new DateOnly(2026, 10, 8), period.Id, "task1", person.Id, DateTime.Now);

        data.Settings.Sound.FilePath = @"C:\sounds\bell.mp3";
        data.Settings.Display.FullScreen = false;

        await store.SaveAsync(data);

        var reloaded = store.Load();
        Assert.False(reloaded.IsFirstRun);
        Assert.Single(reloaded.Data.People);
        Assert.Equal("张三", reloaded.Data.People[0].Name);
        Assert.Equal("组长", reloaded.Data.People[0].Note);
        Assert.Single(reloaded.Data.Rules);
        Assert.Equal(DayOfWeek.Monday, reloaded.Data.Rules[0].Weekly[0].DayOfWeek);
        Assert.Single(reloaded.Data.SpecialDates);
        Assert.Equal(new DateOnly(2026, 10, 7), reloaded.Data.SpecialDates[0].EndDate);
        Assert.Single(reloaded.Data.DateOverrides);
        Assert.Single(reloaded.Data.Completions);
        Assert.Equal(@"C:\sounds\bell.mp3", reloaded.Data.Settings.Sound.FilePath);
        Assert.False(reloaded.Data.Settings.Display.FullScreen);
        Assert.Equal(new TimeOnly(7, 0), reloaded.Data.Periods[0].Start);
    }

    [Fact]
    public async Task CorruptFile_IsPreservedAndRecovered()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.Path);
        var store = new JsonDataStore(paths);

        var data = store.Load().Data;
        data.People.Add(new DutyPerson { Name = "张三" });
        await store.SaveAsync(data);

        // 让 data.json 损坏
        await File.WriteAllTextAsync(store.FilePath, "{ 坏掉的内容 ");

        var result = store.Load();

        Assert.True(result.Recovered);
        Assert.NotNull(result.CorruptFileBackup);
        Assert.True(File.Exists(result.CorruptFileBackup!));
        // .bak 中保存的是上一次成功写入前的内容（不含本次保存的人员），但文件必须可用
        Assert.NotNull(result.Data);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task Save_KeepsPreviousVersionInBakFile()
    {
        using var temp = new TempDir();
        var store = new JsonDataStore(new AppPaths(temp.Path));
        var data = store.Load().Data;

        data.People.Add(new DutyPerson { Name = "张三" });
        await store.SaveAsync(data);

        data.People.Add(new DutyPerson { Name = "李四" });
        await store.SaveAsync(data);

        Assert.True(File.Exists(store.BakFilePath));
        var bak = store.ReadFromFile(store.BakFilePath);
        Assert.NotNull(bak);
        // .bak 是上一次保存的版本（1 人），当前文件是 2 人
        Assert.Single(bak!.People);
        var current = store.Load().Data;
        Assert.Equal(2, current.People.Count);
    }

    [Fact]
    public async Task ManualBackup_CreatesFile()
    {
        using var temp = new TempDir();
        var store = new JsonDataStore(new AppPaths(temp.Path));
        var data = store.Load().Data;
        await store.SaveAsync(data);

        var backup = await store.BackupNowAsync();

        Assert.NotNull(backup);
        Assert.True(File.Exists(backup));
        Assert.NotEmpty(store.ListBackups());
    }

    [Fact]
    public async Task Normalize_RepairsMissingIdsAndDuplicateCompletions()
    {
        using var temp = new TempDir();
        var store = new JsonDataStore(new AppPaths(temp.Path));
        var data = store.Load().Data;

        data.People.Add(new DutyPerson { Id = string.Empty, Name = "张三" });
        data.Completions.Add(new CompletionRecord
        {
            Id = "dup",
            Date = new DateOnly(2026, 1, 1),
            PeriodId = "p",
            TaskId = "t",
            PersonId = "x",
        });
        data.Completions.Add(new CompletionRecord
        {
            Id = "dup",
            Date = new DateOnly(2026, 1, 1),
            PeriodId = "p",
            TaskId = "t",
            PersonId = "x",
        });

        await store.SaveAsync(data);
        var reloaded = store.Load().Data;

        Assert.False(string.IsNullOrWhiteSpace(reloaded.People[0].Id));
        Assert.Single(reloaded.Completions);
    }

    [Fact]
    public async Task TooNewVersion_IsPreservedAndDefaultUsed()
    {
        using var temp = new TempDir();
        var store = new JsonDataStore(new AppPaths(temp.Path));
        var data = store.Load().Data;
        data.SchemaVersion = 99;
        data.People.Add(new DutyPerson { Name = "张三" });
        await store.SaveAsync(data);

        var result = store.Load();

        Assert.True(result.Recovered);
        Assert.Contains("版本", result.Message);
        Assert.Empty(result.Data.People);
        Assert.True(File.Exists(result.CorruptFileBackup));
    }
}

public class ConfigIoServiceTests
{
    [Fact]
    public void ExportAndImport_RoundTrips()
    {
        var service = new ConfigIoService();
        var data = new AppData();
        data.People.Add(new DutyPerson { Name = "张三" });

        var json = service.Export(data);
        var result = service.Import(json);

        Assert.True(result.Success);
        Assert.Single(result.Data!.People);
        Assert.NotEmpty(result.Summary);
    }

    [Fact]
    public void Import_InvalidJson_ReturnsError()
    {
        var service = new ConfigIoService();
        var result = service.Import("{ not json");

        Assert.False(result.Success);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Import_TooNewVersion_ReturnsError()
    {
        var service = new ConfigIoService();
        var json = "{\"schemaVersion\": 99, \"people\": []}";
        var result = service.Import(json);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("版本"));
    }

    [Theory]
    [InlineData("姓名\n张三\n李四", 2)]
    [InlineData("张三\n李四\n王五", 3)]
    [InlineData("张三,李四\n王五", 3)]
    [InlineData("name\r\nTom\r\nJerry", 2)]
    [InlineData("张三\n\n李四\n张三", 2)]
    public void ParsePeopleCsv_ParsesCommonFormats(string content, int expected)
    {
        var names = ConfigIoService.ParsePeopleCsv(content);
        Assert.Equal(expected, names.Count);
    }
}

public class FileLoggerTests : IDisposable
{
    private readonly TempDir _temp = new();

    [Fact]
    public void Logger_WritesFileWithLevelFiltering()
    {
        using var provider = new FileLoggerProvider(_temp.Path, new FileLoggerOptions
        {
            MinimumLevel = LogLevel.Warning,
        });
        var logger = provider.CreateLogger("测试");

        logger.LogInformation("这条不应该写入");
        logger.LogError(new InvalidOperationException("boom"), "出错了 {Value}", 42);

        var files = Directory.GetFiles(_temp.Path, "app-*.log");
        Assert.Single(files);
        var content = File.ReadAllText(files[0]);
        Assert.DoesNotContain("这条不应该写入", content);
        Assert.Contains("[ERR]", content);
        Assert.Contains("boom", content);
        Assert.Contains("42", content);
    }

    public void Dispose() => _temp.Dispose();
}
