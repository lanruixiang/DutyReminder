using DutyReminder.Core.Models;
using DutyReminder.Core.Services;
using DutyReminder.Infrastructure.Storage;

// 生成一份演示用数据文件，方便在开发阶段验证界面与提醒流程。
// 用法：dotnet run --project tools/DutyReminder.SeedDemo -- <输出路径>

var target = args.Length > 0
    ? args[0]
    : Path.Combine(Path.GetTempPath(), "DutyReminder-demo", "data.json");

var data = DefaultDataFactory.CreateDefault();
data.Settings.WelcomeShown = true;

var names = new[] { "张小明", "李小红", "王小刚", "赵小丽", "陈小雨", "刘小军", "周小云", "吴小龙" };
var people = new List<DutyPerson>();
for (var i = 0; i < names.Length; i++)
{
    var person = new DutyPerson { Name = names[i], SortOrder = i };
    data.People.Add(person);
    people.Add(person);
}

var rule = DefaultDataFactory.CreateRule(null, DutyRuleType.Weekly);
rule.Name = "固定星期值日";
rule.Id = Guid.NewGuid().ToString("N");
rule.Weekly.Clear();

var weekdays = new[]
{
    DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
    DayOfWeek.Thursday, DayOfWeek.Friday,
};

for (var i = 0; i < weekdays.Length; i++)
{
    var entry = new WeeklyAssignment { DayOfWeek = weekdays[i] };
    entry.PersonIds.Add(people[i * 2 % people.Count].Id);
    entry.PersonIds.Add(people[(i * 2 + 1) % people.Count].Id);
    rule.Weekly.Add(entry);
}

data.Rules.Add(rule);

// 下周一设为特殊值日（大扫除），用于验证特殊值日规则
var today = DateOnly.FromDateTime(DateTime.Today);
var nextMonday = today.AddDays(((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7 + 7);
var special = new SpecialDate
{
    Kind = SpecialDateKind.SpecialDuty,
    Name = "大扫除",
    StartDate = nextMonday,
    Note = "全员参加，重点清理卫生死角",
};
foreach (var person in people.Take(4))
{
    special.PersonIds.Add(person.Id);
}

data.SpecialDates.Add(special);

// 一个临时调整示例：把明天中午的任务临时改成另外两人
var tomorrow = today.AddDays(1);
var noon = data.Periods.First(p => p.Name == "中午");
var adjust = new DateOverride
{
    Date = tomorrow,
    PeriodId = noon.Id,
    Kind = DateOverrideKind.Adjust,
    Note = "原值日生请假",
};
adjust.AddPersonIds.Add(people[6].Id);
adjust.AddPersonIds.Add(people[7].Id);
data.DateOverrides.Add(adjust);

var json = JsonConfig.Serialize(data);
var directory = Path.GetDirectoryName(Path.GetFullPath(target));
if (!string.IsNullOrEmpty(directory))
{
    Directory.CreateDirectory(directory);
}

File.WriteAllText(target, json);
Console.WriteLine("已生成演示数据：" + Path.GetFullPath(target));
Console.WriteLine($"人员 {data.People.Count} 人，任务 {data.Tasks.Count} 个，规则 {data.Rules.Count} 条。");
