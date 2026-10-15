feat: ModernSVN v0.3.0 工作副本更新

新增 Update：确认工作副本根后更新到 HEAD，忽略 externals，保留本地修改参与合并；新增冲突延后处理并刷新展示，已有冲突时阻止继续更新。取消/失败可能留下部分更新，需要检查实际状态。

确认清单改为可滚动窗口。增加可复用的阶段构建/测试/包检查和 GitHub 发布脚本，不保存认证令牌。Release 构建通过，35 项检查通过，包含真实双工作副本更新/冲突。原 Commit 功能保留。

下载 ModernSVN-0.3.0.vsix，需要 VS2022+ amd64、.NET Framework 4.7.2、svn.exe。尚未完成真实 IDE 界面验收；远程认证及运行中断网仍待验证，因此为预发布版。Add/Delete、Revert、Diff 等继续开发。
