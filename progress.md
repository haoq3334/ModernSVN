# 工作记录

2026-10-15：读取引用聊天，检查目录/Git/工具链。D:\ModernSVN 为空；无可恢复现有源码。完成上游浅克隆和固定提交审查，决定独立第一阶段，不复制 AnkhSVN 源码。

开始实现 Core 与 VSIX 两层，真实 SVN 集成测试使用隔离的本地仓库，不操作用户工作副本。

已完成 Core、AsyncPackage、WPF 窗口、视图/其他窗口命令、取消和错误提示。构建修复设计程序集引用及 VSIX targets 导入；真实 SVN 检测补齐未版本化子目录父级探测与路径规范化。11 项检查通过，包含真实仓库集成及 XML 安全解析；VSIX 包内容核查通过。

已提供 README、上游分析、构建结果和 IDE 待验收清单。VS2022/2026 界面运行仍待验证；Commit/Update/Add/Delete/Revert/Diff 为下一阶段，未实现。无旧业务代码重构。

最终 Release 全量重建成功，0 warning / 0 error。包内注册检查通过；命令资源验证为 _EmptyResource.resources 内的 Menus.ctmenu（不是独立清单资源）。源码目录初始化新 Git 仓库，未创建提交、未配置远程。

2026-10-15 继续阶段二 A：完成 0.2.0 选择性文件 Commit；勾选、说明、确认、提交前状态/范围/kind 校验、非交互执行、失败/取消不确定性提示、完成后刷新。真实测试发现 targets 文件中文编码问题，改为 Unicode 参数 + 长度限制。修复测试冲突 update 等待交互，使用非交互 postpone。

最终 Release 全量构建成功，30 项检查通过，包含 hook 拒绝、真实双工作副本冲突和选中范围验证。记录见 docs/commit-0.2-results.md。未实现 Update/Add/Delete/Revert/Diff 按钮；未执行 IDE 界面验收；未操作用户真实 SVN 仓库。未创建 Git 提交。

2026-10-15 GitHub 交付：用户授权 https://github.com/haoq3334/ModernSVN.git 作为后续开发仓库，阶段完成后提交说明及编译发布包。远程初始为空，默认分支 main，现有账号具备 push 权限；仓库为 private，保持可见性不变。将源码、v0.2.0 VSIX、校验值和验证摘要纳入首次提交，并发布带限制说明的 GitHub 预发布版本；原始构建与测试日志保留本地 artifacts。

连续开发 0.3.0：完成 Update 和可滚动确认清单；工作副本根校验，--ignore-externals / --accept postpone，更新后展示冲突。Release 构建及 35 项检查通过。开始按阶段构建、自动提交和发布，紧接 Add/Delete。

0.3.0 已提交 8765f02 并发布。0.4.0 完成 Add/Delete：递归添加、保留本地内容的计划删除、越界/管理目录/嵌套工作副本/链接拒绝；42 项检查通过。父子选择合并避免重复执行，删除目录同样检查嵌套工作副本。继续 Revert。

0.4.0 已提交 df8b4a8，推送/附件上传成功，最后 API 核验遇 TLS EOF，使用只恢复发布模式核对，不将下阶段改动混入旧版本。0.5.0 Revert 完成，51 项检查通过；所有恢复副本写入隔离测试目录。备份中 diff 命令不能沿用 info 的末尾 @，已通过中文/@ 路径实测修复。继续 Diff。
