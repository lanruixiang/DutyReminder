using System.Text;
using System.Text.Json;
using DutyReminder.Core.Models;
using DutyReminder.Infrastructure.Storage;

namespace DutyReminder.Infrastructure.Services;

public sealed class ConfigImportResult
{
    public AppData? Data { get; set; }

    public List<string> Errors { get; } = new();

    public List<string> Warnings { get; } = new();

    public List<string> Summary { get; } = new();

    public bool Success => Data is not null && Errors.Count == 0;
}

/// <summary>值日配置的导入/导出（JSON）以及人员名单 CSV 解析。</summary>
public sealed class ConfigIoService
{
    public string Export(AppData data) => JsonConfig.Serialize(data);

    /// <summary>导出时生成的文件名。</summary>
    public static string BuildExportFileName() => $"DutyReminder配置-{DateTime.Now:yyyyMMdd-HHmm}.json";

    public ConfigImportResult Import(string json)
    {
        var result = new ConfigImportResult();
        if (string.IsNullOrWhiteSpace(json))
        {
            result.Errors.Add("文件内容为空。");
            return result;
        }

        AppData? data;
        try
        {
            data = JsonConfig.Deserialize<AppData>(json);
        }
        catch (JsonException ex)
        {
            result.Errors.Add("JSON 格式不正确：" + ex.Message);
            return result;
        }

        if (data is null)
        {
            result.Errors.Add("无法读取配置文件，文件内容不是有效的值日配置。");
            return result;
        }

        if (data.SchemaVersion > AppData.CurrentSchemaVersion)
        {
            result.Errors.Add(
                $"配置文件的版本（{data.SchemaVersion}）高于当前程序支持的版本（{AppData.CurrentSchemaVersion}），请升级程序。");
            return result;
        }

        try
        {
            JsonDataStore.Normalize(data);
        }
        catch (Exception ex)
        {
            result.Errors.Add("整理配置数据时出错：" + ex.Message);
            return result;
        }

        // 基本完整性检查
        foreach (var person in data.People.Where(p => string.IsNullOrWhiteSpace(p.Name)))
        {
            result.Warnings.Add("有值日生没有姓名，导入后请补全。");
            break;
        }

        foreach (var duplicate in data.People
                     .GroupBy(p => p.Name.Trim(), StringComparer.CurrentCultureIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            result.Warnings.Add($"配置中存在同名值日生「{duplicate.Key}」。");
        }

        foreach (var task in data.Tasks.Where(t => data.FindPeriod(t.PeriodId) is null))
        {
            result.Warnings.Add($"任务「{task.Name}」所属时间段不存在。");
        }

        result.Summary.Add($"值日生：{data.People.Count} 人");
        result.Summary.Add($"卫生任务：{data.Tasks.Count} 项");
        result.Summary.Add($"提醒时间段：{data.Periods.Count} 个");
        result.Summary.Add($"值日规则：{data.Rules.Count} 条");
        result.Summary.Add($"特殊日期：{data.SpecialDates.Count} 条");
        result.Summary.Add($"临时调整：{data.DateOverrides.Count} 条");
        result.Summary.Add($"完成记录：{data.Completions.Count} 条（导入后保留）");

        result.Data = data;
        return result;
    }

    /// <summary>
    /// 解析人员名单 CSV：每行一个姓名，也支持逗号/分号/制表符分隔的多列。
    /// 第一行如果包含「姓名 / name / 学生」等表头会被忽略。
    /// </summary>
    public static List<string> ParsePeopleCsv(string content)
    {
        var names = new List<string>();
        if (string.IsNullOrWhiteSpace(content))
        {
            return names;
        }

        var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var isFirst = true;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var separator = line.Contains('\t') ? '\t' : line.Contains(';') ? ';' : line.Contains('，') ? '，' : line.Contains(',') ? ',' : '\0';
            var cells = separator == '\0'
                ? new[] { line }
                : line.Split(separator).Select(c => c.Trim().Trim('"')).ToArray();

            if (isFirst)
            {
                isFirst = false;
                var joined = string.Join("", cells);
                if (joined.Contains("姓名") || joined.Equals("name", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            foreach (var cell in cells)
            {
                var name = cell.Trim().Trim('"');
                if (name.Length == 0 || name.Length > 30)
                {
                    continue;
                }

                if (seen.Add(name))
                {
                    names.Add(name);
                }
            }
        }

        return names;
    }

    /// <summary>生成人员名单 CSV 模板（带 UTF-8 BOM，便于 Excel 正确显示中文）。</summary>
    public static string BuildPeopleCsvTemplate()
    {
        var sb = new StringBuilder();
        sb.AppendLine("姓名");
        sb.AppendLine("张三");
        sb.AppendLine("李四");
        return sb.ToString();
    }
}
