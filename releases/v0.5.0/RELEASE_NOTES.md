feat: ModernSVN v0.5.0 带恢复副本的选择性撤销

新增 Revert：确认范围后撤销所选文件/目录（递归），执行前保存文件原文、属性 diff 补丁和状态/范围清单。默认副本位于 %LOCALAPPDATA%/ModernSVN/Recovery，备份失败不启动撤销，结果显示副本路径。备份位置不能位于当前工作副本内。副本不自动清除；恢复时需手动核对 manifest、files 和 changes.patch。

保留其他未选中目标；撤销计划新增不删除本地文件。复杂移动暂拒绝，后续阶段处理。Release 构建通过，51 项检查通过，包括二次范围校验、修改内容保留和属性补丁。修复 diff 的本地路径 @ 参数语义，发布脚本支持网络故障后仅恢复上传。

VS2022+ amd64，依赖 .NET Framework 4.7.2、svn.exe；真实 IDE 验收待执行，预发布。下一阶段 Diff。
