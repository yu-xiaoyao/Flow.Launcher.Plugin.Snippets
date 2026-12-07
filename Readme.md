# Flow.Launcher.Plugin.Snippets

这是一个用于 [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) 的 Snippets 插件。

## 基本用法

在 Flow Launcher 中输入：

```text
sp <关键词>
```

搜索 Snippet，按回车复制；如果启用了自动粘贴，复制后还会粘贴到上一次输入位置。

## 功能

- 按名称或文件夹搜索和管理 Snippet；
- 添加、编辑和删除 Snippet；
- 可选的自动粘贴；
- 支持日期、时间和时间戳动态变量，例如 `{{date}}`、`{{time}}`、`{{timestamp}}`；
- 支持从 Markdown 文件或目录导入提示词。

## Markdown 导入

Snippets 设置面板支持把 Markdown 提示词导入内置 SQLite 数据库。

这里的“配置”指 Snippets 设置面板中的“Markdown 导入目标文件夹”字段。本功能导入的是 Markdown 文件或目录，不导入 JSON、插件配置文件或其他配置文件。

### 配置和导入步骤

1. 打开 Flow Launcher 设置，进入 **Snippets** 插件设置；
2. 填写 **Markdown 导入目标文件夹**。该字段必填，没有隐式默认值；
3. 点击 **导入 Markdown 文件**，选择一个 `.md` 文件；或者点击 **导入 Markdown 目录**，递归导入目录下的全部 `.md` 文件；
4. 查看导入结果摘要，其中包含导入、跳过、空文件和失败数量。

### 导入规则

- 文件名去掉 `.md` 后作为 Snippet 名称；
- 只有文件开头的 YAML frontmatter 会被删除；正文中出现的 `---` 会保留；
- 目标文件夹中已有的同名 Snippet 会跳过，不覆盖原内容；
- 同一批次中的重复名称也会跳过，名称比较不区分大小写；
- 源 Markdown 文件不会被修改；
- 导入后的 Snippet 是独立副本，后续编辑不会同步回 Markdown；
- 无法读取、非法 UTF-8、frontmatter 未闭合、空文件和无法访问的目录会计入失败或空文件统计，其他有效文件仍会继续导入；
- 为避免递归链接造成循环，目录 junction 和其他 reparse point 会跳过。

## 复制和粘贴

### 复制方式

- `0. Flow Launcher API`：使用 Flow Launcher 的 `PluginInitContext.API.CopyToClipboard`；
- `1. Dotnet API`：使用 .NET 的 `System.Windows.Clipboard.SetText()`；
- `2. Win32 Native API`：使用 `kernel32.dll` 和 `user32.dll` 复制文本。

### 自动粘贴

启用后，Snippet 会复制到剪贴板，并自动粘贴到上一次获得输入焦点的窗口。以管理员身份运行的程序可能无法接收自动粘贴。

推荐设置：

- 自动粘贴方式：`3. Flow Windows Visibility Changed and send Ctrl + V`；
- 模拟 Ctrl+V 方式：`Simple`；
- 自动粘贴延迟：`50` 毫秒。

## 搜索和显示

### 关键词匹配模式

**模糊匹配（Flow）**：例如输入 `eass`，可以匹配 `dev-pass`、`test-password`。

**连续匹配（Like）**：只有连续字符可以匹配，例如 `ev-pass`、`dev-pass` 或 `v-pas` 可以匹配 `dev-pass`。

### 文件夹筛选

使用 `:f` 筛选文件夹。具体格式由“搜索文件夹模式”设置决定：

```text
sp :f 文件夹名 Snippet名称
sp Snippet名称 :f 文件夹名
```

也可以在设置中关闭文件夹筛选。

### 结果显示

可以选择是否在搜索结果中显示文件夹名称和文件夹图标。

## 动态变量

启用“动态变量”后，Snippet 中的变量会在使用时展开。

### 日期变量

- `{{date}}`：ISO 格式日期，例如 `2026-02-10`；
- `{{date:format}}`：自定义格式日期，例如 `{{date:MM/dd/yyyy}}`；
- `{{year}}`、`{{month}}`、`{{day}}`：年、月、日。

### 时间变量

- `{{time}}`：24 小时制时间，例如 `14:30:45`；
- `{{time:format}}`：自定义格式时间，例如 `{{time:hh:mm tt}}`；
- `{{hour}}`、`{{minute}}`、`{{second}}`：小时、分钟、秒。

### 组合变量

- `{{datetime}}`：日期和时间；
- `{{datetime:format}}`：自定义格式的日期和时间；
- `{{timestamp}}`：Unix 时间戳，单位为秒。

自定义格式可以参考 [.NET 日期和时间格式](https://learn.microsoft.com/zh-cn/dotnet/standard/base-types/custom-date-and-time-format-strings)。

示例：

```text
log_{{date}}.txt
Meeting notes - {{datetime}}
backup_{{timestamp}}.zip
```

## 版本兼容

v3 使用 SQLite 存储，数据库文件位置为：

```text
%APPDATA%\FlowLauncher\Settings\Plugins\Flow.Launcher.Plugin.Snippets\snippets.db
```

从 v2 升级到 v3 时，旧数据会迁移到新的 SQLite 表。v1 的简单存储格式不兼容 v3，升级前请先导出或备份数据。

## 截图

### 推荐设置

![](Resources/v3_recommended_settings.png)

### Flow 设置

![](Resources/v3_flow_settings.png)

### Snippet 管理

![](Resources/v3_manage.png)

### 右键菜单

![](Resources/v3_context_menu.png)

### 添加文件夹

![](Resources/v3_add_folder.png)

### 添加 Snippet

![](Resources/v3_add_folder.png)

## 资源

图标来源于 [Icons8](https://icons8.com/icons)。
