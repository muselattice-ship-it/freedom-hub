# Freedom Hub

**[下载 Windows 64 位免安装版](https://github.com/muselattice-ship-it/freedom-hub/releases/latest)** · [留言和建议](https://github.com/muselattice-ship-it/freedom-hub/issues/1) · [报告问题](https://github.com/muselattice-ship-it/freedom-hub/issues/new/choose)

在 Releases 的 Assets 中下载 FreedomHub-Windows-x64.zip，全部解压到可写目录，双击 FreedomHub.exe。首次体验可先打开 Demo.cmd。请保留 runtime 等配套文件。需要 Windows 10/11 x64 和 .NET Framework 4.8，无需安装 Python。更新前请备份数据。下方编译说明供源码用户使用。

**把不同项目生成的 Markdown 报告，收进一个本地桌面收件箱。**

A local-first Windows inbox for Markdown reports. Separate reading from action, track revisions and keep your data on your own machine.

[使用指南](docs/usage.zh-CN.md) · [报告协议](docs/03_MD协议与测试.md) · [自动化提示词](报告提示词/01_通用自动化报告提示词.txt) · [贡献指南](CONTRIBUTING.md) · [MIT](LICENSE)

一份构建日报可以同时包含「测试全部通过」和「请确认发布时间」。前者进入未读，打开即已读。后者进入待办，只有勾选完成才会移出。报告修订后，条目标识不变就能保留处理记录。

## 跨分类阅读

![Freedom Hub 阅读中心，含五个模拟分类](docs/reader.png)

从「优先处理」开始，先核对逾期和今天到期的任务，再看还没读或没做的重点。要回查处理过的内容，选「重点」或「已完成」。阅读中心可以组合分类、签发日期和搜索词，按 F11 可专注阅读，J / K 只预览。

当前源码支持独立调节阅读窗口和正文字号。列表和按钮一起偏小时点「界面」，只想放大正文时点「A+」。阅读区底部可连续预览上一条和下一条，调整界面和预览时会保留未读状态。

## 快速体验

**Windows 桌面版**使用 C# WinForms 和 Python。准备 64 位 Windows、.NET Framework 4.8、PowerShell 7 和 Python 3.11。确保终端能运行 python.exe。仓库提供源码，首次使用需编译。

~~~powershell
git clone https://github.com/muselattice-ship-it/freedom-hub.git
cd freedom-hub
pwsh -NoProfile -File .\build.ps1
.\Demo.cmd
~~~

也可以从 GitHub 的 Code 菜单下载 ZIP，解压后在项目目录运行最后两行。点「载入演示报告」体验五个分类的消息、待办与优先处理。正式使用时运行 Start.cmd，选择监听目录或将报告放入 Inbox。演示和正式数据库相互隔离。

**只想体验阅读与分类**时，可直接运行以下命令，启动兼容版网页界面。该模式只监听本机回环地址，部分桌面管理功能不可用。

~~~console
python hub.py --demo
~~~

## 如何接入自己的项目

1. 让脚本或 AI 定期生成一份 UTF-8 Markdown。参考[模拟样例](报告提示词/示例)或直接复用[输出提示词](报告提示词/01_通用自动化报告提示词.txt)。
2. 为每类任务固定 task_id，为每期报告设置独立 id。修改同一期报告时递增 revision。
3. 将文件完整写入监听目录。建议先写 .part，完成后改为 .md。应用每两秒扫描一次，连续两次稳定后入库。

Freedom Hub 负责接收文件。定时执行、联网研究和跨设备同步由报告生成方负责。

## 主要功能

| 使用场景 | 桌面端行为 |
| --- | --- |
| 阅读日报 | 分类计数、签发日筛选、条目和 ID 搜索、专注阅读与字号调节 |
| 处理任务 | 优先处理、截止日期、完成与恢复、消息和待办互转 |
| 检查漏报 | 按任务标识和北京时间提示当天未到的报告 |
| 本地维护 | SQLite 快照、恢复前保护副本、自动重连与隐私显示模式 |

## 复用与开发

| 入口 | 用途 |
| --- | --- |
| [core.py](core.py) | 校验 YAML 文件头、解析条目、稳定扫描与 SQLite 存储 |
| [desktop_worker.py](desktop_worker.py) | 桌面端与 Python 之间的逐行 JSON 通信 |
| [Desktop.cs](Desktop.cs) | Windows 悬浮窗、阅读状态、Markdown 排版与系统托盘 |
| [Reader.cs](Reader.cs) | 分类导航、条目列表、优先级显示和自适应阅读布局 |
| [recovery.py](recovery.py) | 数据库快照、轮换与恢复 |
| [hub.py](hub.py) | 可选的本地网页入口 |

在其他 Python 项目中可直接调用解析器，不需要启动桌面端或创建数据库。

~~~python
from pathlib import Path
from core import parse

metadata, markdown = parse(Path("samples/01_github.md").read_bytes())
for item in metadata["items"]:
    print("待办" if item["action_required"] else "消息", item["title"])
~~~

## 数据与许可

数据库、设置和恢复点以明文存放。隐私模式只隐藏界面和提醒。请将个人报告保存在仓库之外或受忽略的 Inbox 中，提交前检查文件清单。详见[安全说明](SECURITY.md)。

项目采用 [MIT License](LICENSE)，可复制、修改、商用和再发布，请保留版权及许可声明。内附的 PyYAML 6.0.3 Python 源码遵循其[原始许可证](PyYAML-LICENSE.txt)。本仓库未附带个人数据库、正式收件箱或预编译程序。

## 维护与发布

[更新日志](CHANGELOG.md) · [发布流程](AGENTS.md) · [构建记录](https://github.com/muselattice-ship-it/freedom-hub/actions/workflows/portable.yml)
