# ModernSVN 0.2 — 选择性 Commit 预览

**0.8.0** 新增解决方案资源管理器右键入口、自动刷新、解决方案切换保护和“设置与会话认证”。交互认证需 SVN 1.10+，密码仅内存并通过 stdin 传递，非秘密偏好保存到 `%LOCALAPPDATA%/ModernSVN/settings.xml`。[下载 0.8.0](https://github.com/haoq3334/ModernSVN/releases/tag/v0.8.0)。

**0.7.0** 支持目录/复制/移动提交：确认前展示实际展开范围，执行前再检查。新增“标记已解决…”（手工编辑后保留 working）、移动双方撤销和 `%LOCALAPPDATA%/ModernSVN/Logs` 操作记录。[下载 0.7.0](https://github.com/haoq3334/ModernSVN/releases/tag/v0.7.0)。下方旧阶段限制由本条更新。

**0.6.0** 新增“查看差异”：勾选或选中一行，打开只读统一差异（含属性）；未版本化文件为内容预览，二进制/过大文件显示提示。[下载 0.6.0](https://github.com/haoq3334/ModernSVN/releases/tag/v0.6.0)。

**0.5.0** 新增“撤销修改…”：执行前默认在 `%LOCALAPPDATA%/ModernSVN/Recovery` 留存恢复副本；`files` 为原文、`changes.patch` 为文本/属性差异、`manifest.xml` 为范围。备份失败不撤销，恢复副本需自行保管、核对和手动恢复。[下载 0.5.0](https://github.com/haoq3334/ModernSVN/releases/tag/v0.5.0)。

**0.4.0**：新增“添加…”（目录递归、尊重忽略规则）与“标记删除…”（目录递归，但保留本地文件，下次提交生效）。重复父子目标折叠，禁止 SVN 管理目录、嵌套工作副本和链接。[下载 0.4.0](https://github.com/haoq3334/ModernSVN/releases/tag/v0.4.0)。

当前阶段版本 **0.3.0**，新增“更新工作副本”操作。[最新阶段下载](https://github.com/haoq3334/ModernSVN/releases/tag/v0.3.0)。更新会合并本地修改，冲突延后处理，不更新 externals；若已有冲突需先解决。下方 0.2 内容保留作为提交功能说明。

源码仓库：[haoq3334/ModernSVN](https://github.com/haoq3334/ModernSVN)。下载：[v0.2.0 预发布版](https://github.com/haoq3334/ModernSVN/releases/tag/v0.2.0)，或仓库 releases/v0.2.0 目录。私有仓库的下载需要访问权限。

面向 Visual Studio 2022 及兼容后续版本的 SVN VSIX。当前实现 WPF Pending Changes、本地工作副本检测、状态列表、刷新/取消和选择性文件提交。不是完整 SCC provider；未注册为 VS 源代码管理提供程序，没有文件图标覆盖或自动刷新。

## 构建

需要 Visual Studio 2022+ 的 Visual Studio 扩展开发工作负载、.NET Framework 4.7.2 targeting pack 和 NuGet 访问。使用 Developer PowerShell：

```powershell
msbuild ModernSVN.sln /restore /p:Configuration=Release
```

产物 `src/ModernSvn.Vsix/bin/Release/net472/ModernSvn.Vsix.vsix`。构建记录及包检查见 docs/build-results.md。VSIX 未签名，开发预览使用。

0.2 新增 Commit 的验证与当前限制见 docs/commit-0.2-results.md；artifacts/ModernSVN-0.2.0.vsix 为本次交付安装包。

## 使用

1. 安装支持 XML info/status 的 SVN 1.9+ 命令行客户端；推荐当前受维护版本。将 svn.exe 加入 PATH，或设置环境变量 MODERNSVN_SVN_EXE 为可执行文件绝对路径。不要把命令参数写入此变量。修改环境变量后重启 VS。
2. 关闭 Visual Studio，双击 VSIX 安装；开发调试优先使用实验实例 `/RootSuffix Exp`，避免影响日常配置。
3. 打开 SVN 工作副本中的解决方案，通过 **视图 → 其他窗口 → ModernSVN Pending Changes** 打开窗口。
4. 默认检测当前解决方案目录，也可手动输入工作副本内目录后刷新。检测根目录使用 `svn info --xml`，列表使用根目录的 `svn status --xml`，会包含根目录内解决方案之外的更改。
5. 保存编辑器文件后手动刷新。未版本化目录遵循 SVN 默认显示方式，不递归列出其中每一个文件；忽略项和未改动项不显示。文字状态保留 SVN 原值（modified、added、deleted、missing、unversioned、conflicted 等），属性和树冲突单独显示。

无工作副本、路径不存在、SVN 缺失或读取失败均显示错误并清空旧列表。读取超时为每条命令 60 秒，可取消；不调用远程状态检查、不保存凭据。

## 提交所选文件

先保存编辑器文件，刷新后逐项勾选“提交”列，填写说明，点击“提交所选文件…”。确认框列出工作副本、完整目标清单和说明；取消确认框不会执行 SVN 写入。执行前会再次读取状态并检查每个目标，全部通过后才启动一次 commit。

目前支持独立文件的文本/属性修改，以及通过其他 SVN 客户端已计划的文件新增/删除；插件本身尚无 Add/Delete 按钮。拒绝目录、根目录、冲突、未版本化、丢失、复制、移动、切换或其他工作副本目标。父目录尚未提交的新增文件可能由 SVN 拒绝，需先通过完整客户端处理目录。

使用 `--depth empty` 限制范围；所选路径总参数超过 28000 字符时要求拆批，避免 Windows 命令行长度问题。提交说明通过 UTF-8 临时文件传递，路径使用 Unicode 参数，不使用受本机代码页影响的 targets 文件。

提交采用非交互模式，使用现有 SVN 配置和认证缓存，不弹出凭据输入框，不绕过证书检查。提交超时 300 秒；取消只会尝试停止客户端进程，不能保证撤销服务器已完成的事务。若报错/超时/取消，先刷新并用 SVN 日志确认结果，再决定是否重试。成功后刷新列表并清空说明，失败时保留说明；操作结果留在窗口中供复制，暂不持久化为审计日志。

## 验证

```powershell
msbuild tests/ModernSvn.Tests/ModernSvn.Tests.csproj /restore /p:Configuration=Release
& ./tests/ModernSvn.Tests/bin/Release/net472/ModernSvn.Tests.exe 'D:\software\TortoiseSVN\bin\svn.exe' 'D:\software\TortoiseSVN\bin\svnadmin.exe'
```

测试创建隔离本地仓库，保留 fixture 供复查。最后两个程序路径改为自己的安装位置；svnadmin 是测试依赖，插件使用只需要 svn。

## 后续范围

接下来为 Update → Add/Delete → Revert → Diff，以及目录/移动/复制提交、认证交互、持久化操作日志。当前 0.2 已包含真实 Commit 写操作。

AnkhSVN 调查和复用决策见 findings.md；本项目没有复制上游代码，也没有随包分发 SVN。项目新代码许可证尚待项目所有者选择；不把 AnkhSVN 的 Apache 2.0 自动套用为本项目授权。
