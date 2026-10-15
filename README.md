# ModernSVN 0.12.1

**0.12.1修复0.12.0菜单点击无响应：刷新命令绑定导致WPF初始化失败。安装新版并重启VS。现在构建流程包含3项真实编译WPF加载检查，异常也会显示错误及本地日志位置。**

面向 Visual Studio 2022 及兼容后续版本的 AnkhSVN 风格 SVN 插件，当前为预发布。

[下载 VSIX、校验值及测试结果](https://github.com/haoq3334/ModernSVN/releases/tag/v0.12.1)。仓库目前私有，下载需要访问权限。

已实现 Pending Changes、工作副本检测、Commit、Update、Add/Delete、Revert、Diff、手工冲突解决、会话认证、操作日志、右键入口、自动刷新及可选 SCC 状态图标。独立实现，未复制 AnkhSVN 代码或资源；上游分析见 findings.md。

## 使用

需要 Windows、VS2022+、.NET Framework 4.7.2、SVN 1.10+ 命令行。安装 VSIX 后重启，在“视图 → 其他窗口 → ModernSVN Pending Changes”打开。打开工作副本中的解决方案或填写路径并刷新。设置中可指定 svn.exe。

外部SVN客户端必须支持路径字符：英文Windows上的部分SVN构建会把中文参数转换为问号。本机中文系统测试通过，但英文系统默认工具实测失败。CI另以一次性SVN工具的UTF-8进程清单验证；插件不会修改用户安装的SVN。遇到此问题需使用支持Unicode的客户端/系统配置，当前不能宣称覆盖所有系统语言组合。

勾选目标后执行操作。Commit 填写说明并确认实际展开范围，支持目录、复制和移动，执行前再次校验。Update 更新整个工作副本至 HEAD，跳过 externals，有冲突时拒绝。Add 递归且尊重忽略规则；Delete 标记删除并保留本地内容，之后另行提交。Revert 在恢复副本成功保存后执行。Diff 提供只读文本/属性差异，二进制及大文件有边界提示。Resolve 需先手工处理内容，再标记 working 已解决。

密码仅保存在会话内存，通过 UTF-8 标准输入传递，不写入命令行、配置或 SVN 密码缓存。非秘密设置位于 `%LOCALAPPDATA%/ModernSVN/settings.xml`，恢复副本位于 Recovery，日志位于 Logs。恢复副本包含原文件、状态、补丁和清单，需要自行保管并手工恢复。取消写操作后应刷新核对实际结果。

SCC provider 需手动选择，切换可能关闭当前解决方案，请先保存再重新打开。项目系统图标矩阵仍待验收。

## 构建与验证

需要 VS 扩展开发工具、MSBuild、.NET Framework 4.7.2 targeting pack、NuGet 及 svn/svnadmin/svnserve。

```powershell
./scripts/Build-Stage.ps1 -Version 0.12.1
```

本机 Release 构建0警告0错误，86项隔离 SVN/集成检查通过，包括中文路径、提交范围、移动/复制、撤销副本、冲突、真实中文密码认证及取消。产物在 releases/v0.12.1。该版认证使用直接字节管道，避免Framework自动stdin写入器的编码标记，包含UTF-8 BOM宿主条件回归。

0.11.0本机及VS2022与VS2026的CI构建均成功，各86项检查通过，详见[运行结果](https://github.com/haoq3334/ModernSVN/actions/runs/38726325028)及docs/ci-results.md。英文runner使用一次性UTF-8 SVN进程清单，工具条件不可省略。

0.11.0改善窄窗口滚动、深色列表及输入框、Alt+R刷新和Alt+C提交预览，并提供包含路径的辅助功能标签。实际在实验实例观察到440像素浮动窗口列表和滚动条，完整主题/DPI矩阵仍待验。

VS2026 实际验证窗口、状态、Diff、单文件提交和 provider 切换，详见 docs/ide-acceptance.md。VS2022安装、完整右键/图标及所有操作界面、主题/DPI矩阵尚未验收，因此保持预发布。后续兼容版本仍需实际验证。


## 0.12 紧凑界面

顶部工具栏保留“提交”，刷新、取消、更新、差异及设置使用图标（悬停查看说明）。提交说明位于列表上方，列表占据剩余空间。

右键任意记录可查看差异、添加、标记删除、撤销或标记已解决；灰色菜单表示当前状态不适用。右键只针对当前项，目录范围仍需确认。批量操作需勾选记录，再使用工具栏“勾选项”菜单；提交始终针对勾选项并预览实际范围。Alt+R刷新，Alt+C提交预览。

0.12本机和VS2022/VS2026 CI构建及各86项隔离SVN检查通过（运行38728901013）；新菜单实际宿主交互和完整主题/DPI矩阵尚未验收，维持预发布。
