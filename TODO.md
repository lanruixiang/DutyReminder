# 开发进度（TODO）

最后更新：2026-12-05

## 一、总体状态

| 项目 | 状态 |
| --- | --- |
| 需求分析 / 架构设计 | ✅ 完成 |
| Domain（模型 + 规则引擎 + 时间调度） | ✅ 完成 |
| 持久化 / 日志 / Windows 集成 | ✅ 完成 |
| WPF 界面（11 个界面 + 提醒窗口 + 对话框） | ✅ 完成 |
| 自动化测试（55 项） | ✅ 全部通过 |
| Release 自包含发布 + ZIP | ✅ 完成 |
| ZIP 解压运行验证 | ✅ 完成（详见下方测试记录） |
| 最终构建 / 发布 / 验证 | ✅ 0 错误 0 警告；55 项测试通过；ZIP 已重新生成并解压验证 |

---

## 二、已完成事项

### 1. 工程与基础设施
- [x] .NET 10（SDK 10.0.404）解决方案 `DutyReminder.slnx`，5 个项目：
      Core / Infrastructure / App / Core.Tests / Infrastructure.Tests
- [x] 关闭隐式 using + 全局 using，解决 WPF 与 WinForms 同时引用导致的类型冲突
- [x] 依赖注入（Microsoft.Extensions.DependencyInjection）与统一日志（自有滚动文件日志）
- [x] 应用清单：PerMonitorV2 DPI、asInvoker（不需要管理员）、longPathAware
- [x] 应用图标与默认提示音由脚本本地生成（`scripts/generate-assets.ps1`），无外网依赖

### 2. Core 领域层
- [x] 数据模型：AppData / DutyPerson / DutyTask / ReminderPeriod / DutyRule / SpecialDate /
      DateOverride / OverrideTask / CompletionRecord / AppSettings
- [x] SchoolCalendar：节假日、补课日、周末跳过、上课日计数
- [x] RotationCalculator：锚点 + 上课日/自然日计数，支持跨月、跨年、闰年、锚点前日期
- [x] ScheduleEngine：完整优先级（完全覆盖 > 临时调整 > 特殊值日 > 按日期 > 固定星期 > 轮换），
      冲突提示、规则来源说明、虚拟"值日"任务
- [x] ReminderTime：时间段判断、跨午夜、边界计算、暂停与自动恢复
- [x] CompletionService：稳定组合主键、幂等完成、按日期/时段统计
- [x] ReminderSnapshot：预览与提醒窗口共用的展示模型
- [x] DefaultDataFactory、RuleSummaryBuilder、DataValidator（配置检查）

### 3. Infrastructure
- [x] JsonDataStore：原子写入（临时文件 + File.Replace + data.bak.json）、
      损坏文件自动恢复、版本过新拒绝加载、每日备份（保留 60 天）、手动备份、Normalize 修复
- [x] AppPaths：数据目录固定 `%LOCALAPPDATA%\DutyReminder`，可用环境变量覆盖（测试用）
- [x] FileLoggerProvider：按天切分、单文件 5MB 上限、按保留天数清理
- [x] AutoStartService：HKCU Run 用户级自启动（`--autostart`），关闭时删除
- [x] SingleInstanceGuard：命名 Mutex + 激活事件，重复启动唤醒已有实例
- [x] ConfigIoService：JSON 导入导出（含校验摘要）、人员 CSV 解析与模板

### 4. App（WPF / MVVM）
- [x] AppState：唯一数据入口、700ms 防抖自动保存、集合变化跟踪、暂停控制
- [x] ReminderSchedulerService：边界驱动调度（3–60 秒唤醒）、启动即检查、配置变化重算、
      暂停感知、签名去重
- [x] ReminderWindowManager：窗口复用、音效、完成回调、最小化语义、强制关闭
- [x] TrayIconService：单实例托盘图标、220×44 触摸友好菜单、气泡提示
- [x] AudioService：MediaPlayer 异步播放、循环间隔、失败回退系统提示音
- [x] 界面：首页 / 值日表（规则、预览、特殊日期、临时调整、导入导出）/ 人员管理 / 任务管理 /
      时间设置 / 外观设置 / 音效设置 / 系统设置 / 提醒窗口 / 通用对话框
- [x] 统一主题 Theme.xaml（字体、颜色、圆角、按钮、卡片、列表、滚动条、Chip 多选）
- [x] 触屏适配：主要按钮 ≥52px 高、底部大动作条、无悬停依赖、可滚动
- [x] 关闭窗口最小化到托盘并气泡提示；托盘左键打开界面；单实例二次启动唤醒主窗口
- [x] 全局异常处理：界面线程异常记录并提示，后台异常记录到日志

### 5. 本次迭代修复 / 改进
- [x] 补齐 `ScheduleViewModel` 与 5 个子视图（规则 / 预览 / 特殊日期 / 临时调整 / 导入导出）
- [x] 重写 `App.xaml(.cs)`：DI、单实例、托盘、调度、退出流程、异常处理
- [x] 修复图标资源类型（EmbeddedResource → WPF Resource），解决启动时 XAML 解析失败
- [x] 修复 `RulesViewModel` 适用范围下拉在刷新后丢失选中项
- [x] 修复 `ReminderTaskRowViewModel` / `ReminderPersonRowViewModel` 与其他页面类型重名
- [x] 修复主题中 `SecondaryText` / `CaptionText` 缺少自动换行导致长文本被裁剪
- [x] 人员页搜索框增加占位提示；预览页日期卡片换行布局修正
- [x] 计算属性（ActivePeople / EnabledTasks / EnabledPeriods / EnabledRules / EffectiveEnd）
      加 `[JsonIgnore]`，避免写入数据文件
- [x] "预览提醒"在没有当天值日时自动顺延到最近有值日的一天（不再展示空白窗口）
- [x] 修复蓝底按钮文字显示为黑色的问题（全局隐式 TextBlock 样式覆盖了控件自身的 Foreground），
      主按钮 / 成功按钮 / 危险按钮 / 大按钮统一为加粗白字，蓝底胶囊选中态同样为白字
- [x] 人员列表头像圆圈只显示姓名首字，避免"张…"这类截断；"退出程序"恢复为设计上的深红色

---

## 三、测试记录

### 1. 自动化测试（`dotnet test`）

| 测试项目 | 数量 | 结果 |
| --- | --- | --- |
| DutyReminder.Core.Tests | 39 | ✅ 全部通过 |
| DutyReminder.Infrastructure.Tests | 16 | ✅ 全部通过 |

覆盖：固定星期、周末跳过、循环轮换（上课日/自然日/间隔）、跨月跨年闰年、锚点前日期、
节假日顺延、补课日、按日期规则、特殊值日、完全覆盖、临时调整（加减人/取消任务/临时任务）、
规则冲突提示、按时段隔离、停用人员过滤、跨午夜时间段、边界计算、暂停与恢复、
完成状态幂等、快照构建、JSON 往返、原子保存与 .bak、损坏文件恢复、版本过新拒绝、
手动备份、Normalize 修复、导入导出、CSV 解析、日志级别过滤。

### 2. 实际运行验证（Windows 桌面，1920×1200 @125%）

| 场景 | 方法 | 结果 |
| --- | --- | --- |
| 首次启动生成默认配置 | 解压 ZIP 后直接运行 | ✅ 数据目录与 data.json 自动生成 |
| 主界面 8 个页面 | UI 自动化逐页切换并截图 | ✅ 全部正常渲染，无异常 |
| 值日表 5 个子标签 | 逐一截图 | ✅ 规则 / 预览 / 特殊日期 / 临时调整 / 导入导出均正常 |
| 值日表计算正确性 | 8 人 + 固定星期规则 + 特殊值日 + 临时调整 | ✅ 预览显示的星期、人员、规则来源正确 |
| 提醒窗口（手动预览） | 点击"预览提醒" | ✅ 全屏显示、大字号、进度 0/4 |
| 标记完成 | 点击值日生按钮 | ✅ 变绿显示完成时间、进度 1/4、写入 data.json |
| 到点自动弹出 | 将时间段改到 90 秒后，观察 | ✅ 08:37 自动弹出提醒窗口 |
| 时段结束自动关闭 | 同上，等待结束 | ✅ 08:39 自动关闭 |
| 暂停提醒不弹窗 | 数据中置暂停，等待整个时段 | ✅ 全程未弹出提醒窗口 |
| 提醒窗口最小化 | 点击"—" | ✅ 窗口隐藏，状态保留，时段结束仍自动关闭 |
| 关闭主窗口到托盘 | UIAutomation 关闭窗口 | ✅ 进程存活、窗口隐藏、气泡提示"仍在后台运行" |
| 单实例 | 再次运行 exe | ✅ 只保留 1 个进程，原窗口被唤醒 |
| 托盘菜单 | 展开隐藏图标后右键 | ✅ 提醒正常 / 打开主界面 / 打开今日提醒 / 暂停提醒 / 打开日志目录 / 退出程序 |
| 开机自启动 | 勾选后再取消 | ✅ HKCU Run 写入 `"…DutyReminder.exe" --autostart`，取消后删除 |
| 手动备份 | 点击"立即备份" | ✅ backups 下生成 manual-*.json 与当日 data-*.json |
| 配置检查 | 点击"检查配置" | ✅ 返回"配置检查通过 / 没有发现配置问题" |
| 正常退出 | 点击"退出程序" → 确认 | ✅ 保存数据、保留 .bak、写日志、进程退出 |
| ZIP 解压运行 | `scripts\verify-package.ps1`：解压到 %TEMP%\DR-finalverify 后直接运行 exe | ✅ 进程启动、主窗口标题正确、data.json/data.bak.json 生成、资源齐全、经确认对话框正常退出 |

### 3. 尚未自动化验证的项（需人工确认）

- 音效实际播放（自动化环境无法确认扬声器输出；代码路径已实现并有失败回退）
- 开机自启动后真实重启登录（只验证了注册表写入与删除）
- 125% / 150% 缩放下的视觉细节（已在 125% 下截图确认布局正常，150% 未截图）
- 系统睡眠 / 唤醒与系统时间跳变（代码中已处理，未做真实睡眠测试）

---

## 四、已知问题 / 限制

1. 提醒窗口固定显示在主屏；未提供多显示器选择。
2. 单实例激活使用当前用户会话（Local\）命名对象，多用户同时登录时各自独立运行（符合预期）。
3. 自包含发布体积较大（解压约 158 MB，ZIP 约 65 MB），属于 .NET 自包含 WPF 的正常范围。
4. 覆盖"完全覆盖"任务的编辑使用"任务名称 + 值日生"的简化形式，未提供引用已有任务的 UI。
5. 导入配置会整体替换当前配置（有备份与确认提示），暂不支持"合并导入"。
6. 提醒窗口的"（次日）"标记按当前时间判断，预览其他日期时该文案可能不适用。

---

## 五、后续可考虑

- [ ] 提醒窗口支持多显示器与副屏
- [ ] 值日表打印 / 导出为 PDF 或图片
- [ ] 学期维度统计（每人值日次数）
- [ ] 语音播报值日生姓名

---

## 六、最终交付验证记录（2026-12-05）

| 步骤 | 命令 | 结果 |
| --- | --- | --- |
| Release 构建 | `dotnet build DutyReminder.slnx -c Release` | ✅ 0 个错误、0 个警告 |
| 自动化测试 | `dotnet test DutyReminder.slnx -c Release` | ✅ 39 + 16 = 55 项全部通过 |
| 发布打包 | `powershell -File scripts\publish.ps1 -Version 1.0.0` | ✅ dist\DutyReminder（280 个文件）+ dist\DutyReminder_v1.0.0.zip（65.4 MB） |
| 发布包验证 | `powershell -File scripts\verify-package.ps1` | ✅ 见下表 |

发布包验证输出摘要：

```
解压完成：%TEMP%\DR-finalverify\DutyReminder
可执行文件大小：536064
运行中：True
主窗口标题：值日提醒助手
data.json 存在：True
schemaVersion：1  人员：0  任务：6  时间段：3
Assets\default.wav / app.ico / README.txt 存在：True
点击主界面「退出程序」：True → 确认对话框「退出」按钮：True
退出后进程已结束：True
data.bak.json 存在：True
日志：程序已就绪 → 用户请求退出程序 → 提醒调度器已停止 → 程序即将退出
```

结论：ZIP 解压后可直接运行，不依赖开发环境路径；数据、日志、资源、退出流程全部正常。

交付物位置：

- 可执行目录：`dist\DutyReminder\`（含 DutyReminder.exe、Assets\、README.txt）
- 发布压缩包：`dist\DutyReminder_v1.0.0.zip`
- 发布页面：`page` 分支（仅含 index.html + 截图，可直接部署到网站）
- 使用说明：`docs\README.txt`（同时复制到发布包根目录）
- 开发者文档：`README.md`
- 验证截图：`docs\screenshots\`（首页、值日表预览、提醒窗口、特殊日期、临时调整、托盘菜单）
