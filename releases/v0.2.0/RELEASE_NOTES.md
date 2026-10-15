# ModernSVN v0.2.0 — 预发布版

发布日期：2026-10-15

## 下载与安装

下载同目录或 GitHub Release 附件的 ModernSVN-0.2.0.vsix，关闭 Visual Studio 后双击安装。需要 Visual Studio 2022 或兼容后续版本（amd64）、.NET Framework 4.7.2，以及已安装的 SVN 命令行客户端。将 svn.exe 加入 PATH，或设置 MODERNSVN_SVN_EXE 后重启 Visual Studio。

通过“视图 → 其他窗口 → ModernSVN Pending Changes”打开。先保存编辑器文件、刷新状态，再勾选文件并填写说明提交。安装包未签名。

## 本版功能

- AsyncPackage VSIX 与 WPF Pending Changes 工具窗口。
- 工作副本根目录检测、本地状态、属性变化、树冲突、复制/切换标记。
- 手动刷新、取消和错误提示。
- 独立文件选择性 Commit、提交说明和确认清单。
- 提交前校验工作副本范围、目标类型和最新状态；阻止目录、冲突、移动、复制等暂不支持的目标。
- 提交后刷新；失败/取消/超时提示检查服务端日志，避免误判结果。

## 验证与限制

VS2026 MSBuild Release 全量构建通过，0 警告、0 错误。30 项检查通过，覆盖隔离真实 SVN 仓库的选择性提交、中文多行说明、未选中项保留、hook 拒绝和双工作副本冲突。安装包结构及命令资源检查通过。

**尚未在 VS2022/VS2026 实际 IDE 中安装运行验收，因此本版为预发布版本。** 未提供 Update、Add/Delete、Revert、Diff、目录/移动/复制提交、凭据交互或持久化操作日志。远程断网和运行中取消/超时尚未验证。取消客户端不能保证撤回服务端已完成的提交。

详见 README.md、docs/commit-0.2-results.md、task_plan.md、findings.md、progress.md。附 SHA256SUMS.txt 可校验安装包。仓库若为私有，下载需要仓库访问权限。
