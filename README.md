# 值日提醒助手（DutyReminder）

面向教室一体机 / 班主任电脑的**值日提醒工具**：到达设定时间自动弹出大字号值日提醒窗口，
清晰显示当天每个时间段的任务和值日生，值日生点一下自己的名字即完成。

- 技术栈：C# / .NET 10 LTS / WPF / XAML / MVVM / System.Text.Json
- 完全离线运行，不联网、不上传数据
- 单文件发布目录自包含（self-contained win-x64），目标机器无需安装 .NET

---

## 一、功能介绍

| 模块 | 说明 |
| --- | --- |
| 自动提醒 | 进入时间段自动弹出提醒窗口，离开时间段自动关闭；跨午夜时间段（如 23:00–01:00）同样支持 |
| 任务完成 | 每个时间段独立记录任务完成情况，稳定 ID 幂等保存，重启后不会丢失 |
| 值日规则 | 固定星期、循环轮换（按上课日 / 自然日，可设间隔）、按日期指定，三者可同时使用并带明确优先级 |
| 特殊日期 | 节假日停值日、特殊值日（大扫除）、补课日 |
| 临时调整 | 指定某一天临时增减值日生、取消任务、增加临时任务或完全覆盖 |
| 值日表预览 | 未来 7 / 30 天、任意日期翻页，显示每条安排的规则来源与冲突提示，与提醒窗口共用同一引擎 |
| 人员 / 任务 / 时间段管理 | 批量添加、CSV 导入、启停、排序、引用检查 |
| 外观设置 | 字体大小、颜色、全屏 / 窗口、置顶、透明度，支持按时段单独设置 |
| 音效设置 | 自定义音频、试听、音量、播放一次 / 循环，播放失败自动回退系统提示音 |
| 系统设置 | 开机自启动、暂停（1 小时 / 今天 / 立即）、数据备份与恢复、配置检查、日志目录 |
| 导入导出 | 整套配置导出为 JSON，可在其他电脑导入（导入前自动备份） |
| 系统托盘 | 单实例运行、关闭窗口最小化到托盘、托盘菜单可打开界面 / 暂停 / 退出 |

---

## 二、运行环境

- Windows 10 / Windows 11，64 位
- 发布包为 self-contained，**无需安装 .NET 运行时**
- 触屏一体机、普通鼠标键盘均可使用；已针对 1366×768 / 1920×1080 及 100% / 125% / 150% 缩放检查

## 三、开发环境

- .NET SDK 10.0.404（.NET 10 LTS）
- Windows + WPF 工作负载
- 可选：Visual Studio 2022/2026 或 Rider

```bash
dotnet --version        # 应输出 10.x
dotnet restore DutyReminder.slnx
dotnet build DutyReminder.slnx
```

## 四、构建与测试

```bash
# 编译
dotnet build DutyReminder.slnx -c Debug

# 运行
dotnet run --project src\DutyReminder.App

# 单元测试 + 集成测试（Core 39 项、Infrastructure 16 项）
dotnet test DutyReminder.slnx
```

调试时可以用环境变量把数据目录指向临时目录，避免污染真实数据：

```powershell
$env:DUTYREMINDER_DATA_DIR = "$env:TEMP\DR-test"
dotnet run --project src\DutyReminder.App
```

## 五、发布

```powershell
# 默认版本号 1.0.0，正式包名为 dist\DutyReminder_v1.0.0.zip
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1

# 也可以指定版本号
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1 -Version 1.0.1
```

输出：

```
dist/
├── DutyReminder/              # 自包含运行目录（DutyReminder.exe + 运行时 + Assets）
│   ├── DutyReminder.exe
│   ├── Assets/default.wav
│   ├── Assets/app.ico
│   └── README.txt
└── DutyReminder_v1.0.0.zip    # 发给老师的正式发布包（文件名带版本号）
```

发布后建议跑一次发布包验证（解压到临时目录、启动、校验数据与日志、走正常退出）：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\verify-package.ps1 -Zip dist\DutyReminder_v1.0.0.zip
```

> 发布页（静态网页）保存在 `page` 分支，只包含 `index.html` 与截图，可直接部署到网站根目录。

## 六、数据保存位置

```
%LOCALAPPDATA%\DutyReminder\
├── data.json                 正式数据
├── data.bak.json             上一次保存的版本（原子替换用）
├── backups\
│   ├── data-yyyyMMdd.json    每日自动备份（保留 60 天）
│   ├── manual-*.json         手动备份
│   └── data.corrupt-*.json   损坏文件（自动恢复时保留）
└── logs\app-yyyyMMdd.log     运行日志（按天切分，自动清理）
```

保存策略：序列化到临时文件 → `File.Replace` 原子替换正式文件并保留上一版本；
保存失败不会破坏旧数据；数据文件损坏或版本过新时自动备份并重建。

## 七、项目结构

```
DutyReminder/
├── REQUIREMENTS.md            需求说明
├── AGENTS.md                  开发规范
├── README.md                  本文件
├── TODO.md                    开发进度与已知问题
├── DutyReminder.slnx          解决方案
├── src/
│   ├── DutyReminder.Core/            领域模型 + 规则引擎 + 时间调度（无 UI 依赖）
│   │   ├── Models/                    AppData / DutyRule / 日历模型 / 设置
│   │   ├── Scheduling/                ScheduleEngine、RotationCalculator、ReminderTime、
│   │   │                              CompletionService、ReminderSnapshot、SchoolCalendar
│   │   └── Services/                  DefaultDataFactory、RuleSummaryBuilder、DataValidator
│   ├── DutyReminder.Infrastructure/  持久化、日志、Windows 集成
│   │   ├── Storage/                   JsonDataStore（原子写入 / 备份 / 修复）、AppPaths
│   │   ├── Logging/                   FileLoggerProvider（自有滚动日志）
│   │   ├── Windows/                   AutoStartService（HKCU Run）、SingleInstanceGuard
│   │   └── Services/                  ConfigIoService（导入导出 / CSV）
│   └── DutyReminder.App/             WPF 界面层（MVVM）
│       ├── Services/                  AppState、ReminderSchedulerService、ReminderWindowManager、
│       │                              TrayIconService、AudioService、DialogService
│       ├── ViewModels/                主窗口与各页面 ViewModel（含 Schedule 子页）
│       ├── Views/                     主窗口、提醒窗口、对话框、各页面视图
│       └── Styles/                    Theme.xaml（统一主题）、Converters
├── tests/
│   ├── DutyReminder.Core.Tests/           39 项：规则 / 轮换 / 跨月跨年闰年 / 完成状态 / 快照
│   └── DutyReminder.Infrastructure.Tests/ 16 项：JSON 往返 / 备份恢复 / 日志 / 导入导出 / CSV
├── tools/DutyReminder.SeedDemo/      演示数据生成器（仅开发使用，不打包）
├── scripts/                          资源生成、发布、UI 自动化验证脚本
├── docs/README.txt                   老师用使用说明（随发布包分发）
└── dist/                             发布输出
```

## 八、核心设计说明

### 1. 规则引擎（ScheduleEngine）

优先级由高到低，遇到冲突会在预览中明确提示，不会随机选人：

1. 指定日期完全覆盖（`DateOverride.FullOverride`）
2. 指定日期临时调整（`DateOverride.Adjust`）
3. 特殊日期（特殊值日 / 停值日 / 补课日）
4. 混合规则中的明确覆盖项（按日期规则）
5. 固定星期规则
6. 循环轮换规则

预览、首页、提醒窗口全部调用 `ScheduleEngine.ComputeDay / ComputePeriod`，不存在第二套算法。

### 2. 轮换算法（RotationCalculator）

- 轮换位置 = 从用户设置的**锚点日期**到目标日期之间的上课日（或自然日）个数 ÷ 间隔，
  完全由日期计算，与程序启动时间、运行时长无关；
- 周末、节假日不计入上课日，假期后自然顺延；
- 锚点之前的日期同样可计算（负数取整用 FloorDiv 保证连续）；
- 单测覆盖跨月、跨年、闰年、节假日跳过、锚点前日期等场景。

### 3. 时间调度（ReminderSchedulerService）

- 不使用高频轮询：每次计算"下一个边界"（时间段开始 / 结束 / 暂停到期），
  定时器只需在 3–60 秒之间唤醒；
- 启动时立即检查当前时间（程序在时间段内启动也会弹出提醒）；
- 配置变化、暂停状态变化、系统唤醒后都会重新计算；
- 使用签名去重，同一时间段内不会重复弹窗；全部完成后标记为已处理。

### 4. 完成状态

完成记录主键为 `yyyyMMdd|periodId|taskId|personId`，重复点击幂等，
重启后仍能恢复到已完成状态；不同时间段互不影响。

### 5. 线程模型

调度器在后台计算，所有 UI 操作通过 `Dispatcher.BeginInvoke` 回到界面线程；
音频使用 `MediaPlayer` 异步播放，不阻塞界面；关闭时统一释放托盘图标、音频与定时器。

## 九、界面使用说明

随发布包提供的 `README.txt` 是面向老师的完整操作手册，内容包括：
启动方式、配置值日生 / 任务 / 规则 / 提醒时间、外观与音效、开机自启动、暂停、退出、
数据备份与恢复、常见问题。

## 十、开发辅助脚本

| 脚本 | 用途 |
| --- | --- |
| `scripts/generate-assets.ps1` | 生成应用图标与默认提示音（无需联网） |
| `scripts/publish.ps1` | 自包含 Release 发布 + 打 ZIP |
| `scripts/verify-package.ps1` | 解压 ZIP 到干净目录、启动 exe、校验数据/日志/资源并验证正常退出 |
| `scripts/ui-capture-pages.ps1` | 遍历主界面各页面并截图（UI 自动化） |
| `scripts/ui-click.ps1` | 按名称点击界面元素（支持 Invoke / Select / Toggle） |
| `scripts/test-trigger.ps1` | 构造临近时间段，验证"自动弹出 / 自动关闭" |
| `scripts/test-pause-minimize.ps1` | 验证暂停不弹窗、提醒窗口最小化与时段结束关闭 |

## 十一、已知限制

- 仅支持 Windows（WPF）。
- 提醒窗口按单屏设计（主屏显示），未做多显示器选择。
- 语音朗读、网络同步、远程查看等需求文档中未要求的功能不包含在内。
