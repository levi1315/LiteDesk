# 桌面整理工具 DeskOrganizer 设计

日期：2026-11-30

## 目标

轻量的 Windows 桌面整理工具：开机自启，常驻内存约 20 MB。提供两项功能：

1. 按文件类型分类展示桌面文件，同时隐藏系统桌面图标；
2. 简单待办清单。

## 技术选型

- C# WinForms，目标框架 .NET Framework 4.8（Win10 系统自带）。
- 用系统自带的 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 编译，不引入任何第三方库。
- JSON 读写使用 `System.Web.Extensions` 里的 `JavaScriptSerializer`（框架自带）。
- 产物是单个 `DeskOrganizer.exe`。

## 整体形态

- 启动后在桌面上显示两个半透明深色面板：**文件面板**、**待办面板**；另有一个托盘图标。
- 面板挂在桌面层（WorkerW / Progman），不置顶，按 Win+D 不会被隐藏。
- 拖动标题栏移动面板，拖动边缘调整大小。位置和大小保存到配置文件，下次启动还原。
- 用命名 Mutex 保证只运行一个实例。第二个实例启动后直接退出。

## 文件面板

- 数据来源：用户桌面（`Environment.SpecialFolder.DesktopDirectory`）和公共桌面（`CommonDesktopDirectory`）合并显示，只列顶层条目，不递归。
- 顶部 Tab 固定顺序：应用 / 文件夹 / 文档 / 图片 / 压缩 / 其他。
- 默认分类规则（扩展名不区分大小写，可在 `config.json` 中修改）：
  - 应用：`.lnk .url .exe`
  - 文件夹：所有目录
  - 文档：`.xlsx .xls .csv .docx .doc .pdf .txt .html .htm .pptx .ppt .md`
  - 图片：`.png .jpg .jpeg .gif .bmp .webp .ico .svg`
  - 压缩：`.zip .rar .7z .tar .gz`
  - 其他：不匹配以上任何规则的文件
- 隐藏文件和系统文件（如 `desktop.ini`）不显示。
- 每行显示系统小图标和文件名（`.lnk` 显示时去掉扩展名），列表按名称排序。
- 操作：
  - 双击：用 shell 默认方式打开；
  - 右键菜单：「打开」「打开所在位置」（`explorer /select,"路径"`）。
- 用 `FileSystemWatcher` 监听两个桌面目录的变化，300ms 防抖后整体刷新。
- 文件打开失败时弹出消息框提示，程序不崩溃。

## 悬浮图标（从面板拖出来的条目）

系统的"显示桌面图标"开关只能全部隐藏或全部显示。想单独留在桌面上的条目，由工具自己绘制成悬浮图标（与常见桌面整理工具的原理相同）。

- 拖出：在文件面板里按住某一条拖动，在面板外松开鼠标，就在松开的位置生成一个悬浮图标。用鼠标捕获实现，不使用 OLE 拖放。
- 外观：无边框小窗口，约 76×90。上面是 32px 系统图标，下面是白字带阴影的文件名，最多两行，超出用省略号。背景透明（`TransparencyKey`）。窗口挂在桌面层。
- 操作：
  - 双击：打开文件；
  - 按住拖动：移动位置；
  - 右键菜单：「打开」「打开所在位置」「收回面板」；
  - 拖回文件面板上松开：等同于「收回面板」。
- 已经拖出的条目不再出现在面板的列表里。
- 持久化：`config.json` 的 `floating` 字段保存 `[{ path, x, y }]`。
- 文件被删除或改名时，对应的悬浮图标自动移除。改名后新名字的文件会作为新条目回到面板里。

## 与同类桌面整理工具的冲突

有些桌面整理工具用一个全屏窗口重画壁纸来遮住系统图标，如果和本工具同时运行，两层效果会叠在一起。使用本工具前需要先退出这类工具。本工具不做自动检测。

## 待办面板

- 底部输入框，按回车添加，空白内容忽略。
- 每条待办由勾选框和文本组成。勾选后文本加删除线，并移到列表底部。
- 鼠标悬停在某条上时，右侧显示 ×，点击即删除，不二次确认。
- 未完成的待办按创建时间升序排列，已完成的按完成时间升序排列。

## 隐藏桌面图标

- 启动时记录系统桌面图标当前是否可见，然后隐藏。
- 实现方式：向 `SHELLDLL_DefView` 窗口发送 `WM_COMMAND 0x7402`（即系统"显示桌面图标"开关）；通过 `SysListView32` 窗口是否可见判断当前状态。
- 正常退出时恢复到启动前的状态。
- 托盘菜单提供手动切换。

## 托盘菜单

- 显示桌面图标（勾选项）
- 开机自启（勾选项）：读写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `DeskOrganizer` 值，值为 exe 路径（带引号）
- 退出

## 数据存储

目录：`%AppData%\DeskOrganizer\`

- `config.json`：两个面板的位置和大小、分类规则、当前选中的 Tab、悬浮图标列表。
- `todos.json`：`[{ id, text, done, createdAt, doneAt }]`

写入方式：先写到 `*.tmp`，再用 `File.Replace` 或 `File.Move` 替换原文件。

读取失败时：把坏文件重命名为 `*.bak`，然后使用默认值。

## 代码结构

| 文件 | 职责 |
|---|---|
| `src/Classifier.cs` | 扩展名或目录 → 分类，纯逻辑 |
| `src/TodoStore.cs` | 待办的增删、切换完成状态、排序、持久化 |
| `src/ConfigStore.cs` | 配置模型、默认值、读写 |
| `src/JsonFile.cs` | 原子写入、读取容错 |
| `src/DesktopIcons.cs` | 查询、隐藏、显示系统桌面图标 |
| `src/DesktopPin.cs` | 把窗口挂到桌面层 |
| `src/PanelForm.cs` | 半透明面板基类：标题栏拖动、边缘调整大小 |
| `src/FilePanel.cs` | 文件面板 |
| `src/TodoPanel.cs` | 待办面板 |
| `src/FloatingIcon.cs` | 单个悬浮图标窗口 |
| `src/FloatingManager.cs` | 悬浮图标的创建、收回、持久化，以及与文件面板之间的拖放协调 |
| `src/TrayApp.cs` | `ApplicationContext`、托盘图标、生命周期 |
| `src/Program.cs` | 程序入口、单实例 |
| `tests/Tests.cs` | 控制台测试：Classifier、TodoStore、JsonFile |
| `build.bat` | 编译主程序和测试程序 |

## 测试

- 自动测试：`tests/Tests.cs` 编译成控制台程序，覆盖分类规则、待办排序和持久化往返、损坏 JSON 的回退。
- 手动验证：
  - 启动后隐藏图标，退出后恢复；
  - 新建、删除、重命名桌面文件后面板自动刷新；
  - Win+D 后面板仍然可见；
  - 开机自启的开关生效；
  - 重启程序后面板位置和待办都还在；
  - 拖出悬浮图标、移动它、收回面板都正常，重启后悬浮图标还在。

## 不做（YAGNI）

从资源管理器拖文件进面板、搜索、多个分区、主题设置、待办日期与提醒、时钟和农历。
