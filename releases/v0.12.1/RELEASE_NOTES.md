fix: ModernSVN v0.12.1 修复Pending Changes点击无响应

0.12.0刷新快捷键绑定到不存在的ApplicationCommands.Refresh，导致编译后WPF加载时CommandConverter抛出异常，窗口无法创建；此前只验证编译和SVN功能，未覆盖此路径。

- 改用静态NavigationCommands.Refresh绑定。
- 发布流程新增3项STA编译WPF检查：初始化/布局、命令解析、状态行菜单创建；失败阻止发布。
- 菜单命令失败时显示错误提示，诊断日志保存在%LOCALAPPDATA%/ModernSVN/Logs/window-load-*.txt。
- 修复窗口创建失败后释放空Content可能导致的二次异常。

本机86项SVN检查和3项窗口加载检查通过。CI结果另行补充；自动WPF加载不等于真实IDE、主题/DPI和全部菜单交互验收。保持预发布。安装此修复版并重启日常使用的VS，再从视图/其他窗口打开Pending Changes；不需要重置VS布局或删除工作副本。

最终CI：VS2022和VS2026均通过（86项SVN检查+3项WPF加载检查）：https://github.com/haoq3334/ModernSVN/actions/runs/38742981554。
