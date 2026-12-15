# 参与开发

请从 main 创建短分支。一个 Pull Request 聚焦一个问题，说明复现方法、变更和测试结果。修改协议时请提供模拟报告，并检查旧报告和历史状态能否继续使用。

在仓库根目录运行后端、浏览器筛选和 Windows 桌面检查。第二条需要 Node.js，第三条需要 PowerShell 7 和可用的 Windows 桌面会话。

~~~powershell
python -X utf8 -m unittest test_hub test_desktop test_folders test_release
python -X utf8 test_web.py
pwsh -NoProfile -File .\check.ps1
~~~

提交前运行 git diff --cached --stat，并检查差异中没有真实报告、个人路径、数据库、令牌、设置或备份。截图请使用 Demo.cmd 的模拟数据。
