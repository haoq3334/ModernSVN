# 调查与决策

## 现有项目与环境

- D:\ModernSVN 存在但为空，不是 Git 仓库；首次普通权限读取受限，提高权限读取后确认。
- 当前会话工作区也无现有源码或 Git 仓库。源码先生成在 outputs/ModernSVN。
- 此前聊天可读取，但 assistant 正文是 content-reference 占位符；不推断不可见约定或图片。
- 可用：VS Enterprise 2026 18.10、.NET SDK 10.0.401、TortoiseSVN svn.exe。
- 本次未发现项目 AGENTS.md 和已安装的 Planning with Files / Superpowers SKILL.md。

## AmpScm/AnkhSVN 源码调查

来源 https://github.com/AmpScm/AnkhSVN ，分析提交 075aedd4df62db315ff4954f78485cff15446205（浅克隆保留在工作区 work/AnkhSVN，不纳入交付）。

- LICENSE：Apache License 2.0。若复制或修改代码并分发，应随附许可证、保留相关版权/归属通知、注明修改，并按第 4 条处理适用 NOTICE。商标许可不包含在代码许可中。依赖与素材还须逐项审查。
- src/NOTICE.txt 包含 CollabNet、Apache、CMU、OpenSSL、SharpSvn、Sleepycat/Oracle、Bill Menees 等归属，不能将根 LICENSE 等同为全部运行时依赖已审清。
- src/BUILD.md：VS2022+、.NET Framework 4.7.2、VS 扩展开发工作负载；NuGet SDK / VSSDK / SharpSvn；AsyncPackage；两个 NUnit 测试项目。
- src/Ankh.Package/Ankh.Package.csproj：包依赖 Ankh.Scc、Ankh.Services、Ankh.UI、Ankh.VS 等多个项目及 SharpSvn/UI，GUI 命令由 XSL 转 VSCT。
- src/Ankh.Scc/PendingChangeManager.cs：AnkhService/GlobalService，依赖服务容器、SolutionOpened/Closed、SvnItemsChanged、定时刷新与缓存；不能作为独立 WPF 列表直接移植。
- src/Ankh.Services/Scc/PendingChangeStatus.cs：区分属性变化、树冲突、移动、丢失等状态，启发本实现保留 SVN 原始状态字段，不只展示 Modified。
- src/Ankh.Package/x64/source.extension.vsixmanifest：amd64，VS 下限 17.0。

## 方案

整套 fork 能复用成熟 SCC，但第一阶段将承担服务容器、原生依赖、旧 UI 和打包链的维护成本；只抽 Pending Changes 同样带来跨项目依赖。因此先独立实现 AsyncPackage + WPF + ISvnClient，使用系统安装的 svn.exe 的 XML 输出，无上游源码/图标/二进制复制，不捆绑 SVN。未来可在 ISvnClient 后替换为 SharpSvn，届时重新审依赖和许可证。

命令使用绝对本地路径、固定子命令、--non-interactive 和 -- 分隔；无 shell，不接收用户输入的命令。info 用于确认工作副本及根路径，status 默认覆盖工作副本根（不是仅解决方案目录）；不联网获取仓库状态。

微软兼容模型文档 https://learn.microsoft.com/en-us/visualstudio/extensibility/migration/extension-compatibility 说明 VS2026 支持 17.x API。清单使用 [17.0,) amd64，表示安装目标而非未来所有版本已测试。SDK 固定版本，不使用 VS18 专属 API；实际 VS2022、VS2026 实例验收分别记录。

## 0.2 选择性提交

按现有计划首先实现 Commit，未同时扩展其他操作，保持 Core / VSIX 结构。SVN 命令依据 https://www.visualsvn.com/support/svnbook/ref/svn/c/commit/ 和本机 `svn help commit`。通过明确独立文件列表和 `--depth empty` 防止目录递归包含未勾选内容；目录、移动/复制、切换、冲突及丢失项暂拒绝。提交前重新 status，并以 info 检查 kind=file 和工作副本根。新增目录内文件不自动补父级目标。

实测 UTF-8 targets 文件在本机 SVN 中解析中文路径失败，改为 Unicode 参数列表，参数总长上限 28000；说明仍用 UTF-8 文件和 --encoding UTF-8。所有进程仍不经过 shell。提交失败/取消/超时不能推断服务端未提交，统一提示查日志；只在本地测试仓库执行了写入，未对用户仓库提交。

尚未提供凭据输入、持久化操作日志或变更内容锁定；提交的是执行时磁盘上的选中文件。UI 确认清单不等于内容快照。运行中断网/取消结果尚待真实远程环境验证。

## 0.3 Update

依据本机 svn help update：使用非交互、忽略 externals、accept postpone，不自动选择本地/远程覆盖冲突。已有冲突先拒绝。真实测试证明更新保留不相关本地修改，新增冲突可从 XML 状态读出；命令返回不代表工作副本已无冲突，UI 必须以刷新结果为准。

## 0.4 Add/Delete

删除采用 svn delete --keep-local 而非物理删除，保证修改文件仍留在磁盘；这是计划删除而不是从仓库即时删除。添加递归范围在确认窗口说明，尊重 ignores，不自动补未选中的父目录。共用目标边界检查，拒绝 .svn、reparse point 和 nested WC；目录操作折叠重叠目标。

## 0.5 Revert

先备份 files（包含二进制原文）、属性 patch、status XML 和 manifest，再执行 svn revert --depth infinity。取消不能恢复已撤销内容，因此始终显示副本位置，不伪装成事务回滚。备份失败保持工作副本不变。svn diff 的本地多目标模式与 info/status 的 peg 处理不同：目标不附加末尾 @；实测 Unicode/@ 工作副本恢复场景通过。

## 0.6 Diff

使用 --internal-diff 避免调用用户配置的外部可执行程序。未版本化项无 BASE，不伪造差异；只预览可识别文本（UTF-8/BOM），NUL 二进制提示，超 1 MiB 不加载预览。已受控二进制交由 SVN 的 MIME/差异提示，不使用 --force 转文本。

## 0.7 复杂提交与解决冲突

提交分为计划、确认、重算计划/比较、执行。目录递归纳入受控变化；新父目录和移动对端依赖显式列入确认。复制目录自身隐含整个历史子树，不能称为仅空目录提交。已实测文件/目录复制与移动历史提交。

解决冲突仅执行 --accept working --depth empty；用户负责语义合并，插件检查剩余文本标记并先备份；属性/树冲突也需要先手工处理再确认。操作日志是本地结果记录，不是服务端完整审计。当前不提供自动选边或认证凭据记录。

## 0.8 VS 生命周期与认证

不将密码写入配置/CLI 参数：通过 SVN 1.10+ 的 --password-from-stdin 和 --no-auth-cache，仅保存非秘密偏好。认证失败 stderr 脱敏；XML 状态不进行全局替换，避免短密码破坏 XML。受控 svnserve（127.0.0.1 随机端口）测试真实认证和客户端取消，测试配置/密码均为隔离虚构数据。

自动刷新仅在可见/无勾选/无操作时执行，不丢用户选择、不覆盖结果记录。解决方案切换使用 epoch+挂起上下文，旧操作结束不得重新加载旧根目录。SCC provider 按微软接口文档独立实现，不复制 AnkhSVN 服务框架。

## 0.9 SCC provider

依据微软 Registration and Selection / IVsSccManager2 文档及 SDK 接口签名独立实现三 GUID 注册（包、provider、服务）。不设置 SourceControlProviders 默认值，只有用户主动选择才启用。IVsSccManager2 查询内存快照，默认 status 不含干净文件，故另用 verbose 状态快照区分正常与未知；无缓存项不假定为受控。

参考 https://learn.microsoft.com/en-us/visualstudio/extensibility/internals/registration-and-selection-source-control-vspackage 和 https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.shell.interop.ivssccmanager2 。项目系统 glyph 支持需宿主验收，未复制上游图标/服务框架。仓库浏览等未约定扩展接口返回 E_NOTIMPL，而不是伪装成功。
# 0.10.0 验证发现

0.13：用户截图中路径重复、固定说明框及多列布尔值挤压列表。改为单行工具栏+折叠编辑区、相对路径和中文状态，详细标记仍可查看。VS FrameMode与原生停靠应交给宿主，不用强制Hide（会影响自动隐藏标签）；本次在VS2026实验实例实际确认取消固定后点击代码编辑区会收起并保留标签。后台刷新现在失焦取消且不改变控件可用状态；未唯一证明旧版在所有布局下失效的成因。官方窗口管理资料：https://devblogs.microsoft.com/visualstudio/wpf-in-visual-studio-2010-part-5-window-management/；FrameMode：https://learn.microsoft.com/en-us/dotnet/api/microsoft.visualstudio.shell.vsframemode。

0.12.1故障：0.12.0使用字符串ApplicationCommands.Refresh；该命令不存在，BAML运行时CommandConverter抛出NotSupportedException并包装为XamlParseException，编译及SVN集成检查未发现。使用STA进程实例化编译后PendingChangesControl已复现。改为x:Static NavigationCommands.Refresh后构造/布局、命令解析、状态行菜单创建3项检查通过；Build-Stage现在强制执行该检查，不代替真实VS界面验收。菜单异常现在显示用户错误提示并写本地诊断日志。

0.12用户要求：用图标替换部分文字按钮，提供记录右键菜单。图标采用Windows系统Segoe MDL2 Assets字体而非复制上游资源，每个按钮保留ToolTip和自动化名称。逐行菜单通过ContextMenu.PlacementTarget获取当前DataGridRow，不改动复选框集合；批量仍从勾选项菜单执行。撤销/删除等继续沿用确认和后端校验。

0.11：根控件原有650x560最小尺寸可能使窄停靠区域裁切。改为较小宿主最小尺寸、内部最小工作区和双向滚动，列表仍保留最小可见高度。输入框/表头/列表背景使用VS动态主题资源，选中行使用系统高亮资源；不能由XAML编译推断所有主题/DPI验收通过。

0.10.2：检查Microsoft Framework参考源码Process.cs确认重定向stdin会以Console.InputEncoding创建StreamWriter并启用AutoFlush（https://github.com/microsoft/referencesource/blob/main/System/services/monitoring/system/diagnosticts/Process.cs）。认证现用直接原生字节管道，避开其BOM；测试进程强制UTF-8 BOM输入编码后86项检查通过。CI仅对一次性工具应用UTF-8清单，依据：https://learn.microsoft.com/en-us/windows/apps/design/globalizing/use-utf8-code-page。

中文密码默认StreamWriter/系统代码页传递失败，UTF-8字节stdin通过真实svnserve验证。菜单在SDK17.14、资源、绑定路径及配置刷新后恢复，不能断言唯一原因。切换provider会关闭解决方案；小浮动窗口挤压列表，已调整尺寸但最后布局仍待界面复验。后端检查不代替完整宿主验收。

## 0.13.1 自查
Unloaded 无条件 Cancel，以及 SetContext 在操作保护前 Cancel，可能隐式中断操作。改为隐藏仅取消状态读取、上下文切换延后；Shutdown 保留取消。安静刷新曾因 IsBusy 抑制右键菜单，现允许打断读取并暂停菜单期间刷新。提交 fingerprint 仅含 SVN 状态，内容冻结和真实宿主完整矩阵仍是明确缺口，不能宣称完美。

## 0.14.0 提交准确性
旧 fingerprint 仅含路径和状态标志，无法识别仍为 modified 的文件内容或属性值变化。改为分块 SHA-256、长度编码的状态/版本字段及规范排序的 SVN proplist XML 属性值。删除且保留本地的字节不属于提交内容，跳过。校验不提供文件冻结或事务快照保证。另发现手动刷新清空勾选，改为仅同根恢复仍存在记录。

## 0.15.0 正式版前验收
本机仅安装 VS2026 18.10.3，未安装 VS2022。0.14.0 独立实验实例发现恢复面板目录为空：工具窗口可能在解决方案事件后创建，新增 Loaded 时补取上下文。万文件基线：状态512ms，128逐项选择预检6237ms，执行含再校验7745ms，64MiB校验1552ms；已合并 info 查询以减少进程启动和逐项扫描。性能非硬性承诺。

## 0.15.1 矮面板
0.15.0最终包真实IDE观察到约190px面板展开说明后列表仅剩标题。改为外层滚动后备，内层Grid根据viewport绑定有限高度并按展开状态保留最小高度；保持DataGrid虚拟化。

0.15.1首次实机复验发现外层水平滚动使DataGrid按无限宽度测量，列宽异常；新增viewport宽度约束并保留460px最小内容宽度，补充布局空闲后列宽检查，避免星号列延迟更新造成误判。用户已明确仅支持VS2026，VSIX与CI范围同步收敛。

## 0.15.2 菜单主题回归
用户2026-11-30截图显示深色VS的操作菜单白底白字。实际代码仅给Menu设置ToolWindowText前景，弹出层仍使用默认WPF模板。改用共享的平面ContextMenu/MenuItem模板成对绑定VS背景与文字，工具栏操作改为按钮打开同一菜单样式；行右键复用，显式禁用透明度、悬停与勾选标记。

## 0.16.0 SVN地址
用户要求显示SVN地址。本地路径保持可编辑，新增工作副本根URL只读行。ReadAsync原来只取wcroot-abspath且可能从子文件info起步，现按需要补读根info取url，避免显示子文件URL或repository/root。失败/切换清空地址；读取URL无需远程请求。
