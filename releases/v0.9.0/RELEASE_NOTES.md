feat: ModernSVN v0.9.0 源代码管理 provider 与状态图标

新增可由用户主动启用的 ModernSVN SCC provider，提供项目注册、缓存 glyph 查询与提示。窗口中点击“启用 SVN 状态图标”，或在 VS 源代码管理 provider 选择中选用 ModernSVN；不默认抢占现有 provider、不自动改写 .sln 绑定。

启用后后台读取 verbose SVN 状态区分干净/修改/冲突/删除/未版本化，UI glyph 查询只读缓存，不启动 SVN 进程。项目收到 glyph 变化通知；解决方案切换清理旧缓存。图标采用 VS 内置状态图标，项目系统支持程度需实际宿主验证。

Release 构建通过，81 项后端/集成检查通过，包括真实缓存状态映射和已有全部工作流。pkgdef 已包含 provider/service 注册。正在隔离实验实例开展 IDE 验收，不能用编译或注册文件替代实际图标显示验收。此版本仍预发布，不提供仓库浏览/checkout 或自动解决冲突。
