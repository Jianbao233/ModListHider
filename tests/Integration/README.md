# ModListHider native integration harness

独立 Godot 4.5.1 Mono / .NET 9 无界面项目。链接当前 Core 与 Config 源码，并调用所选版本原生 sts2.dll 的 `ModelIdSerializationCache.Init`、`PeerVersionInfo` 和 `HandshakeManager`。不启动游戏项目、不初始化 SaveManager、不部署 Mod，也不读取或保存玩家配置。用户目录固定为独立 `ModListHiderIntegration`。

```powershell
.\run.ps1 -LogName integration-0113
.\run.ps1 -GameSdkDir 'D:\A-Developing\tools\sts2_sdk_by_version\v0.111.0+build24724944' -LogName integration-0111
.\run.ps1 -LegacySmoke -GameSdkDir 'D:\A-Developing\tools\sts2_sdk_by_version\v0.107.1' -LogName integration-0107
```

可通过 `-GodotExecutable`、`-GameSdkDir`、`-GameDataDir` 覆盖本地依赖路径。GameDataDir 仅提供 Sentry 运行时依赖；此独立项目没有 Sentry GDExtension，原生自动初始化会跳过。脚本只在本目录生成缓存与日志，校验实际加载 sts2.dll 的 SHA-256，并要求引擎退出码为零且出现 `MLH_INTEGRATION_PASS`。两个版本共享构建输出，须顺序运行。

覆盖范围：

- xxHash32 与 System.IO.Hashing 的长短输入和 UTF-8 向量一致。
- 真实 native hash 与完整快照一致；隐藏玩法 model 和 epoch 后的投影等于实际移除其内容后重新初始化原生 cache 的结果。涵盖 SavedProperty 顺序、私有属性、跨模型属性名复用、非玩法 model 与 epoch。
- 原生 hash 自检不匹配、无法归属的外部类型、其他 patch 替换握手 hash 时保留两类名单的过滤结果和输入 hash。0.4.1 也覆盖缺失版本、非标准版本、前缀、构建信息、数字后缀 ID 和归属恢复。
- 真实 HandshakeManager 在 Host / Client 两侧验证原始名单不匹配、仅隐藏名单后 hash 不匹配、强制隐藏后的双向通过、真实游戏版本不匹配仍拒绝。
- 同一 manager 面向多个 peer 的身份快照不随后续设置改变；新连接使用新设置。
- 实际 Harmony struct 返回值 box/Apply/unbox hook，以及普通、强制、隐藏非玩法 Mod、全隐藏模式。现代原生名单 getter 保持原状。
- Hash、正反向 NetId 映射、SavedProperty cache 和所有 bit width 不被身份投影改写。

日志中的预期 ERROR/WARN 来自负向测试，包括不匹配版本、未归属类型和投影回退；最终 pass marker 才是验收结果。

2026-11-14 的 0.4.0 历史验证如下。0.4.1 新增的测试结果见 docs/VALIDATION.md。

| SDK | 断言 | fixture 原生 hash | 隐藏 ExtraB 投影 / 真实移除内容后 hash | 日志 |
| --- | ---: | ---: | ---: | --- |
| v0.111.0+build24724944 | 149 通过 | 1009811254 | 2685772140 | `bin/integration-0111.log` |
| v0.113.0+build26625880 | 149 通过 | 2180489550 | 4083737869 | `bin/integration-0113.log` |

v0.107.1 使用独立 `LegacyRunner` 入口完成 **35 项 list-only smoke**：真实 `InitialGameInfoMessage.Basic` struct transpiler、两个名单 getter postfix、普通/全隐藏，以及 Force 标志只提示不支持投影。额外单独卸载 getter postfix 后，Basic 自身仍独立完成过滤。旧原生 Cache.Init 对完整内建内容产生 20 categories / 1622 entries / 57 epochs，hash 为 3954186980；所有测试期间 hash、正反向 NetId map 与 bit width 保持不变。日志为 `bin/integration-0107.log`。之后已切回现代默认模式并重新通过 149 项断言。

三个 SDK 的实际加载模块 MVID 与哈希 DLL 一致，且 DLL SHA-256 与脚本指定 SDK 相符。现代 fixture hash 仅用于本测试数据，不能作为正式游戏的固定值。旧版独立入口只用内存 Mod 清单与真实 cache，不初始化 ModelDb 实例、SaveManager 或正式游戏。

这验证本地原生 hash/握手逻辑和 Harmony 注入，不等同于 Steam/ENet 网络对局、实际玩法同步、UI 交互或 Workshop 发布验收。旧 0.107 hash 算法与现代 fixture 不兼容，旧版仅验证普通名单隐藏与不支持投影的能力限制。
