# 0.10.2 跨版本构建结果

## 0.13.0 布局与焦点保护

源码857f86a的[运行38847095043](https://github.com/haoq3334/ModernSVN/actions/runs/38847095043)通过VS2022及VS2026构建，各86项SVN检查和7项WPF检查通过。新增检查覆盖相对路径、冲突汇总、280像素面板列表空间和折叠草稿保留；原生自动隐藏的独立VS2026实测见docs/ide-0.13-results.md，不能由CI替代。

## 0.12.1 窗口打不开修复

源码8e0d81f的[运行38742981554](https://github.com/haoq3334/ModernSVN/actions/runs/38742981554)通过VS2022和VS2026构建，包含86项SVN回归及新增3项编译WPF初始化/布局、命令解析、记录菜单创建检查。该检查能覆盖0.12.0的运行时CommandConverter异常，仍不代替真实IDE全部交互验收。

## 0.12.0 更新

源码ae8e3c0的[运行38728901013](https://github.com/haoq3334/ModernSVN/actions/runs/38728901013)中，VS2022及VS2026两个job均success，各86项检查通过。新图标及右键菜单的实际宿主交互仍待验收；CI覆盖构建和后端回归。

## 0.11.0 更新

源码a90923e的[运行38726325028](https://github.com/haoq3334/ModernSVN/actions/runs/38726325028)中，VS2022与VS2026两个job均success，各86项检查通过。此为当前版本结果；下文保留0.10.2诊断历史与工具条件。

运行：https://github.com/haoq3334/ModernSVN/actions/runs/38721817901

源码提交：8fdcee7。windows-2022（VS2022）和windows-2025-vs2026（VS2026）均成功构建，各86项隔离检查通过，构建证据保存在对应Actions artifacts。

工具条件：固定TortoiseSVN 1.14.9.29743发行包的SVN 1.14.5命令行；一次性runner工具应用UTF-8进程清单，使英文Windows支持中文路径。插件不修改用户安装的工具，不能把这项CI配置理解为所有用户系统语言组合已通过。

保留失败运行38718386421、38718789578、38719222009、38720012860和38720663584，依次暴露缺少工具、中文路径转换及stdin密码问题。0.10.1仅去掉换行未解决认证。0.10.2避开Framework自动stdin写入器后，本机和双版本CI全部通过。

CI是构建与真实隔离SVN集成检查，不包含VS界面安装或自动点击验收。实际界面边界见ide-acceptance.md，仍保持预发布。
