# Freedom Hub 维护与发布

仓库为 https://github.com/muselattice-ship-it/freedom-hub 。先核对远端 main、工作区差异和最新 Release。保留未提交改动，避免覆盖日用版。公开仓库只用模拟样本。检查待提交文件及差异，排除个人报告、数据库、设置、令牌、备份与本机路径。

## 日常维护

普通提交、PR 和 Actions 手动运行只验证和构建。使用 Python 3.11、Node、Windows PowerShell 7，运行 python release.py check、python -m unittest discover、python test_web.py 和 pwsh -NoProfile -File ./check.ps1。按需更新 README 和使用指南。

## 用户明确要求发布时

1. 同步 main 并检查最近标签。修复默认 patch，功能 minor，不兼容变更 major。运行 python release.py patch "说明本次修复" "第二项变化"（换成实际级别和内容）。核对 VERSION、Desktop.cs、CHANGELOG.md。脚本只改本地文件。
2. 重新验证，审阅后将发布提交作为 main 推送的最后一个提交。提交信息必须严格使用脚本输出的一行，例如 release v1.0.1，无正文。若通过 PR 合并，最终提交也需符合此格式。禁止强推或覆盖已有标签。
3. 跟踪 .github/workflows/portable.yml 的 package 和 publish。确认 Release、公开 ZIP 和 SHA256SUMS.txt，报告下载、日志和反馈链接。失败时先核实是否已经发布，勿盲目递增或覆盖。
4. 新项目复用时先替换仓库地址、编译入口、版本标记、依赖、测试、打包清单和反馈链接。先做无发布演练，再按授权发布。
