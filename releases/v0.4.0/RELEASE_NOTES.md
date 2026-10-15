feat: ModernSVN v0.4.0 添加与保留本地文件的删除

新增 Add：对勾选的未版本化文件/目录递归添加，遵循 SVN ignore。新增 Delete：对勾选项计划删除，下次 Commit 生效，使用 --keep-local 保留磁盘文件及修改内容。操作前确认递归范围，不自动提交。

新增范围、管理目录、嵌套工作副本和链接检查；阻止冲突/移动/复制等复杂目标。重复父子目标合并为父目录。Update、Commit 保持可用。Release 构建与 42 项检查通过；真实 IDE 验收待执行，预发布使用。

下载 ModernSVN-0.4.0.vsix，依赖 VS2022+ amd64、.NET Framework 4.7.2 和 svn.exe。Revert/Diff 和复杂提交仍在后续阶段。
