# 完整游戏双进程 LAN 测试

适用基线：Windows，Slay the Spire 2 v0.115.0 / Build27301894，PowerShell 7.4+、.NET 9。
该入口启动两个完整游戏 EXE，经原生 fastmp / ENet LAN 联机；区别于 tests/Integration 的进程内 SDK 验证。

## JML 与快速 SL 可选测试

在两个隔离目录中都加载工坊版 JmcModLib 1.10.2 和 QuickSL 1.9.2。用 -WorkshopRoot 指定本机的 2868840 工坊内容目录。测试读取 3747526103 和 3747539544，不修改订阅目录。测试不会分发这两个模组。

先执行下面的 16 个常规场景，再运行附加场景。把两轮输出的实际 runs 子目录传给 Audit.ps1。

~~~powershell
$cases = foreach ($pair in 'on-on','off-off','on-off','off-on') {
    foreach ($mode in 'client-all','host-force','client-single') { "jml-$pair-$mode" }
}
.\tests\Multiplayer\Run.ps1 -Cases $cases -WorkRoot '<独立测试目录>' -SkipBuild
.\tests\Multiplayer\Audit.ps1 -IncludeQuickSL -RunRoots @('<常规结果>','<附加结果>') -Output '<独立测试目录>/audit-all.json'
~~~

名称中的两个开关依次为房主、客机。每组只有一端装 ModListHider，分别覆盖客机全部隐藏、房主全部强制隐藏、客机逐项隐藏 QuickSL。开关一致时核对双端地图快照，不一致时要求 ModMismatch。开启时 QuickSL 名称和 JML 功能标记必须同时出现在双方实际接收的对应名单中。关闭时两者都应从玩法名单消失。测试范围不含发起多人读档。

## 运行

先构建候选 staging，再从项目根目录运行：

~~~powershell
.\package-release.ps1
.\tests\Multiplayer\Run.ps1 -WorkRoot '<独立测试目录>'
.\tests\Multiplayer\Audit.ps1 -RunRoots '<上述输出的 run 目录>' -Output '<独立测试目录>/audit.json'
~~~

Run.ps1 默认构建独立观察 Mod 和三组内容夹具，然后执行全部 16 个场景。已有相同构建可加 -SkipBuild。
单项复现可用 -Cases force-client,force-host。最终 Audit.ps1 要求全部 16 个场景和必要控制组；分批运行时传入多个 -RunRoots，同名场景采用时间戳最新的结果，同时保留全部尝试索引。空结果、缺控制组、标签与目录不符都会失败。

运行前检查当前工作目录下已有的游戏进程和指定 UDP 端口是否被占用。默认端口 33771，可用 -Port 35872 另选。只有确认宿主 PID 已监听该端口才启动客户端。
多批并行时，先构建一次观察器、夹具和候选包。各批次使用 -SkipBuild、不同的 -Port 和 -WorkRoot。-CacheDir 可指定同一磁盘上已有的、已校验的 runtime-cache 目录以共享游戏运行文件。首次准备缓存请单批运行并省略 -CacheDir。
每个场景串行运行两端，超时或失败只终止当前脚本启动的 PID；单个场景失败不会删除证据。

## 隔离及观测

- 游戏运行文件复制到 runtime-cache 并逐文件 SHA-256 校验。场景目录仅硬链接这份不可修改的运行文件；Mod、manifest、release_info、APPDATA、TEMP 各端独立。
- 两端使用 --headless --audio-driver Dummy --force-steam=off，原生 --fastmp host_standard|join 与 clientId 1/1000。不会读取或修改日常游戏存档、启停 Steam 或发布工坊。
- 观察 Mod 无 ModListHider 依赖且 affects_gameplay=false。它只在显式 --mlh-test 下启用，记录真实构造的网络服务身份、线上的握手结果、NetError、原生日志、模型 hash 和位宽。
- 不手造 PeerVersionInfo，不设置 TestMode，不替换握手判定或模型缓存。测试观察器仅在指定场景注入游戏版本差异，或在 LocalDefault 执行期间临时移除额外模型程序集的归属。前后核对原生缓存。
- 成功场景使用原生 Lobby 设置 Ironclad/Silent、ready；宿主通过原生 DebugSeedOverride 固定种子 MLH20261114。等待两端真实 RunManager、MapRoom 和可见 NRun 节点，再进行双端完成/退出屏障。
- 观察文件使用原子替换及 Windows delete sharing；短暂文件锁有界重试，永久输出错误单独标为 observer-io。原生预期拒绝只在已有对应实际握手/NetError 证据时允许。归属缺失场景逐次核对故障、原生 ContentSorter 的确切报错和恢复次数。其他运行错误失败。

## 场景

A = MLHSharedA，B = MLHExtraB，WideB = MLHWideB。三个均由游戏原生 ModManager/ModelDb 加载并真实影响模型数据库。它们提供模型和 SavedProperty，不添加战斗逻辑或资源。双端始终安装观察 Mod；表中的“无内容 Mod”并非零观察代码。

| 场景 | 宿主 / 客机 | 预期 |
|---|---|---|
| baseline | 无内容 Mod / 无内容 Mod | 握手、选人、开局到地图 |
| same-content | A+B / A+B | 同上；无 Hider 的完整缓存控制组 |
| unhidden-client | A / A+B+Hider，未隐藏 | ModMismatch |
| list-only-client | A / A+B+Hider，仅名单隐藏 B | VersionMismatch（hash 不同） |
| force-client | A / A+B+Hider，强制隐藏 B | 握手、选人、开局到地图 |
| force-host | A+B+Hider，强制隐藏 B / A | 同上 |
| force-all-client | 无内容 Mod / A+B+Hider，全部强制隐藏 | 同上 |
| force-all-host | A+B+Hider，全部强制隐藏 / 无内容 Mod | 同上 |
| visible-version-mismatch | A v1 / A v2+B+Hider，强制隐藏 B | 可见 A 版本仍导致 ModMismatch |
| game-version-mismatch | A / A+B+Hider，强制隐藏 B，广告游戏版本不同 | VersionMismatch |
| normal-prefixed | A / A+B+Hider，B 版本为 v1.0.0，普通隐藏 | 名单一致，原生内容 hash 不同，VersionMismatch |
| force-prefixed | 同上，改用强制隐藏 | 握手、选人、开局到地图 |
| force-metadata | 同上，B 版本为 1.0.0-beta+7 | 握手、选人、开局到地图 |
| unknown-owner | A / A+B+Hider，强制隐藏 B，暂时解除 B 的程序集关联 | 保留 A，B 不出现在名单中，原始 hash 导致 VersionMismatch |
| unknown-owner-all | 无内容 Mod / A+B+Hider，强制隐藏全部，解除同一关联 | 两类名单均为空，原始 hash 导致 VersionMismatch |
| wide-client | A / A+WideB+Hider，强制隐藏 WideB | 位宽边界诊断，保留实际玩法结果 |

WideB 令类别位宽从 5 变为 6，其他三类位宽不变。运行器保留其探索性失败而继续输出；完整审计不会把失败包装为开局成功，要求其最终 PASS、无未解释错误及双端地图快照一致。本次成功只覆盖到 MapRoom，不能外推为整局兼容。

## 证据与验收

每次运行位于 runs/<时间戳>/<case>/：scenario.json、两端最终 JSON、stdout/stderr，以及实际加载的独立游戏/Mod/配置目录。results.json 汇总所有场景；Runner 在退出后重新读 JSON，Audit 也再次读取最终文件。

Audit 校验实际 Mod 和程序集、双端真实进程及用户目录、收发身份一致、按隐藏规则生成的两名单、原生缓存与位宽不变，并与无 Hider 控制组交叉比较；成功场景还比较种子、角色、血量、MapRoom 和房间栈快照。CurrentRoomCount 是房间栈深度，不是地图进度计数。

2026-12-12 在游戏 0.115.0 上完成 0.4.1 本地双端测试。16 组场景的 956 项检查全部通过，9 组双方进入地图，7 组按预期拒绝。两组归属异常由观察器临时移除测试程序集的归属信息触发。详见 docs/VALIDATION.md。

2026-11-14 本地结果：11 场景符合预期，最终证据审计 585 项通过，内容夹具独立验证 94 项通过。详情见 docs/VALIDATION.md。

未覆盖 Steam P2P、跨机器网络、实战出牌、完整对局、存档重连、长期稳定性及真实渲染 UI。保留原始引擎 stderr；headless/退出资源提示与业务网络错误分别解读，不宣称日志完全无 ERROR。
