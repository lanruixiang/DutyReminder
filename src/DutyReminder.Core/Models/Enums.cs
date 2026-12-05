namespace DutyReminder.Core.Models;

/// <summary>值日规则的种类。</summary>
public enum DutyRuleType
{
    /// <summary>固定星期规则：每周一到周日的值日安排。</summary>
    Weekly = 0,

    /// <summary>循环轮换规则（含周期规则）：按日期锚点轮换分组。</summary>
    Rotation = 1,

    /// <summary>按日期规则：直接指定某些日期的值日生。</summary>
    FixedDate = 2,
}

/// <summary>任务的值日生来源。</summary>
public enum TaskAssignmentMode
{
    /// <summary>使用值日规则计算出的当天值日生。</summary>
    FromRule = 0,

    /// <summary>固定使用任务上配置的值日生。</summary>
    Explicit = 1,
}

/// <summary>特殊日期种类。</summary>
public enum SpecialDateKind
{
    /// <summary>不需要值日（节假日、停课等）。</summary>
    NoDuty = 0,

    /// <summary>特殊值日日期（例如大扫除，指定值日生）。</summary>
    SpecialDuty = 1,

    /// <summary>补课日：周末也按上课日计算。</summary>
    MakeupDay = 2,
}

/// <summary>临时调整的种类。</summary>
public enum DateOverrideKind
{
    /// <summary>指定日期完全覆盖原有安排。</summary>
    FullOverride = 0,

    /// <summary>在原安排基础上临时增加/移除值日生或任务。</summary>
    Adjust = 1,
}

/// <summary>轮换的计数方式。</summary>
public enum RotationCycleMode
{
    /// <summary>按自然日计数（周末、节假日同样占用轮换位置）。</summary>
    CalendarDays = 0,

    /// <summary>按上课日计数（自动跳过周末、节假日，假期后自然顺延）。</summary>
    SchoolDays = 1,
}

/// <summary>提醒音效播放方式。</summary>
public enum SoundPlayMode
{
    /// <summary>弹出时播放一次。</summary>
    Once = 0,

    /// <summary>循环播放，直到提醒窗口被处理或关闭。</summary>
    Loop = 1,
}
