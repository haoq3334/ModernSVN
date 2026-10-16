# ModernSVN 项目工作约定

- 以当前源码和运行证据为准；先检查 Git 状态，不覆盖用户未提交修改。
- 连续维护 task_plan.md、findings.md、progress.md；调查、实现、验证、阶段提交，再继续下一阶段。
- 用户已授权每阶段验证后提交/推送 https://github.com/haoq3334/ModernSVN.git 并发布编译包；不需要逐阶段重复询问。禁止强制推送覆盖历史，不改变仓库可见性。
- 构建与集成验证：`./scripts/Build-Stage.ps1 -Version x.y.z`；需要 VS MSBuild、.NET Framework 4.7.2 targeting pack、SVN 1.10+、svnadmin、svnserve。
- 发布前编写 releases/vx.y.z/RELEASE_NOTES.md，说明功能、测试和限制；`./scripts/Publish-Stage.ps1 -Version x.y.z`；网络中断后用 `-ResumeRelease` 仅补充发布，不混入新阶段代码。
- 测试只操作 artifacts 中隔离仓库，不对用户真实 SVN 仓库写入；不提交测试仓库、bin/obj、凭据、含账号信息的宿主日志。
- 源码不复制 AnkhSVN 代码、图标或二进制；若后续复用，先重新审查 Apache-2.0/NOTICE 和依赖条件。
- VSIX 构建通过、包注册通过、真实 IDE 验收分开记录。未完成的宿主/版本/项目系统验证不得描述为通过；未充分验收的版本保持 prerelease。
- 不为了复刻全部 AnkhSVN 改造整个架构；当前约定范围是 Pending Changes、Commit/Update/Add/Delete/Revert/Diff、手工冲突处理、认证、日志与 VS 集成。

- 2026-10-16 用户收敛支持范围为 VS2026（18.x）；VS2022暂不作为发布门槛，不承诺兼容。新VSIX限制为[18.0,19.0)，CI以VS2026为目标。
