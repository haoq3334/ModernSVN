# 阶段一历史构建与测试结果（2026-10-15）

本文保留初始阶段快照，以下“未实现/未测试”不代表当前版本。0.10.0当前证据见 releases/v0.10.0/tests.txt、verification.txt 与 docs/ide-acceptance.md；当前Release构建0警告0错误，85项检查通过，宿主验收为部分完成。

## 已验证

- Windows amd64；Visual Studio Enterprise 2026 18.10.12224.181；MSBuild 18.10；.NET Framework 4.7.2 目标。
- 固定依赖 Microsoft.VisualStudio.SDK 17.5.33428.388、Microsoft.VSSDK.BuildTools 17.5.4072（与分析的上游一致）。
- Release 解决方案构建成功并生成真实 VSIX。构建日志见 artifacts/build.log。
- 最终全量重建 0 warning / 0 error；包内 pkgdef 包/工具窗口注册存在，程序集资源容器内 Menus.ctmenu 存在。
- VSIX 内容检查：extension.vsixmanifest、ModernSvn.Vsix.dll、ModernSvn.Core.dll、ModernSvn.Vsix.pkgdef、内容类型与 catalog/manifest 元数据；未捆绑 SVN 或 AnkhSVN。
- 本地 svnadmin 仓库集成检查和解析检查共 11 项通过，测试程序退出码 0。详见 artifacts/tests.log。
- 真实 SVN：干净工作副本；中文/空格/@ 路径；未版本化子目录向上检测根；文本和属性修改；受控文件丢失；未版本化项；计划新增；非工作副本错误；预先取消；SVN 可执行文件缺失。
- 解析 fixture：冲突/复制/切换标记、XML 转义；拒绝 DTD。

## 修复与限制

构建过程中修复 System.Design 引用缺失和 VSSDK 打包 targets 未导入（最初只有 DLL，未当作 VSIX 成功）。WPF async void 路由事件在有异常处理的 LoadPathAsync 外保留事件签名，局部注明抑制 VSTHRD100。

真实测试补齐未版本化子目录的父级 info 探测、Windows 路径规范化；测试初始化曾对已版本化根执行 add，后改为明确文件目标。失败 fixture 保留在开发工作区 artifacts/svn-fixture*，交付 ZIP 仅包含最终日志，不携带临时仓库。

没有执行 Visual Studio 界面安装、工具窗口打开或截图验收；没有本机 VS2022 安装可用于实际宿主测试。VS2026 的编译成功不等于运行验收。未测试运行中取消、60 秒超时、真实冲突仓库、超大工作副本、ARM64、身份认证、网络仓库写操作。状态 XML 默认不展示正常/忽略项；不会捕获未保存编辑器缓冲区。目录切换需手动输入或从菜单重新打开窗口。

## IDE 验收清单（待执行）

分别在 VS2022 与 VS2026 的实验实例验证：

- [ ] 安装/卸载 VSIX 成功，无包加载错误，ActivityLog 无 ModernSVN 异常。
- [ ] 视图 → 其他窗口菜单存在；WPF 工具窗口可停靠、关闭和重新打开。
- [ ] 打开 SVN 解决方案，默认目录正确，根目录范围提示清楚。
- [ ] 改动/新增/丢失/属性/冲突显示正确，手动刷新无 UI 卡死。
- [ ] 空列表、无工作副本、无 SVN 可执行文件、取消、错误后的旧列表清理。
- [ ] 浅色/深色主题、高 DPI、键盘操作和读屏标签。

后续写操作仍未实现；当前不应替代完整 AnkhSVN 或其他生产 SVN 客户端。
