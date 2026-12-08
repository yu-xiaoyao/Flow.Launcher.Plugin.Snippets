# Flow.Launcher.Plugin.Snippets（简体中文）

这是用于 [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) 的 Snippets 插件。英文说明请查看 [Readme.md](Readme.md)。

## 基本用法

在 Flow Launcher 中输入 `sp <关键词>` 搜索 Snippet。选中结果后按回车复制；如果启用了自动粘贴，内容还会粘贴到上一次输入位置。

## Markdown 导入

Snippets 设置面板可以把 Markdown 提示词导入内置数据库。本功能导入 Markdown 文件或目录，不导入 JSON 或插件配置文件。

### 配置和导入

1. 打开 Flow Launcher 设置，进入 **Snippets** 插件设置。
2. 点击“选择 Markdown 文件”选择单个 `.md` 文件，或点击“选择 Markdown 目录”选择一个目录。
3. 选择来源后，设置面板会显示导入目标下拉框和所选来源路径。
4. 单文件默认目标为“未分类”；目录默认目标为所选目录名称。下拉框也可改选“未分类”或其他已有 Snippets 文件夹。
5. 确认目标后点击“开始导入”。仅选择来源不会写入数据库；重新选择来源会将目标重置为该来源对应的默认值。
6. 查看导入摘要中的导入、跳过、空文件和失败数量。

### 导入规则

- 文件名（不含 `.md`）作为 Snippet 名称，正文作为 Snippet 内容。
- 只剥离文件开头的 YAML frontmatter；正文中的 `---` 会保留。
- 所选目标中已存在的同名 Snippet 会跳过，不覆盖；不同目标中的同名 Snippet 可以并存。
- 同批次重复名称也会跳过，名称比较不区分大小写。
- 源 Markdown 不会被修改；导入后的 Snippet 是独立副本，不会与源文件同步。
- 空文件、非法 UTF-8、frontmatter 未闭合、无法读取的文件和无法访问的目录会报告；其余有效文件继续导入。
- 为避免循环，目录 junction 和其他 reparse point 不会递归进入。

## 复制和自动粘贴

复制方式可选 Flow Launcher API、.NET 剪贴板 API 或 Win32 API。启用自动粘贴后，Snippet 会粘贴到上一次输入焦点所在窗口；以管理员身份运行的程序可能无法接收自动粘贴。

推荐设置：

- 自动粘贴方式：`3. Flow Windows Visibility Changed and send Ctrl + V`
- 模拟 Ctrl+V 方式：`Simple`
- 自动粘贴延迟：`50` 毫秒

## 搜索和显示

支持模糊匹配和连续匹配。可在设置中配置文件夹筛选方式；筛选参数为 `:f`，例如：

```text
sp :f 文件夹名 Snippet名称
sp Snippet名称 :f 文件夹名
```

也可以设置是否在结果中显示文件夹名称和图标。

## 动态变量

启用动态变量后，Snippet 使用时会展开以下变量：

- 日期：`{{date}}`、`{{date:format}}`、`{{year}}`、`{{month}}`、`{{day}}`
- 时间：`{{time}}`、`{{time:format}}`、`{{hour}}`、`{{minute}}`、`{{second}}`
- 组合：`{{datetime}}`、`{{datetime:format}}`、`{{timestamp}}`

自定义日期格式请参考 [.NET 日期和时间格式文档](https://learn.microsoft.com/zh-cn/dotnet/standard/base-types/custom-date-and-time-format-strings)。

## 数据存储和版本兼容

v3 使用 SQLite。数据库默认位置：

```text
%APPDATA%\FlowLauncher\Settings\Plugins\Flow.Launcher.Plugin.Snippets\snippets.db
```

从 v2 升级时，旧数据会迁移到 v3 SQLite 表。v1 简单存储格式不能直接升级到 v3，请在升级前备份数据。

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

图标来源：[Icons8](https://icons8.com/icons)。
