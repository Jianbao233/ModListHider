# 联机屏蔽 / MP Mod Hider

版本 **0.4.2**。在游戏的模组管理页面选择要从联机握手隐藏的 Mod；本地 Mod 继续运行。

## 使用

- **小眼睛**：按 Mod 选择隐藏，设置使用 manifest ID 保存。
- **大眼睛 / 全部隐藏**：隐藏所有 Mod，关闭后恢复小眼睛的选择。
- **强制隐藏**：默认关闭。开启后，在支持的游戏构建中，联机名单与模型数据库 hash 都按隐藏后的内容生成。设置在下一次建房、入房时生效。

普通隐藏仅过滤名单，不改变 hash；会改变玩法内容或增加内容的 Mod 即使名字已经隐藏，仍可能因内容 hash 不一致而被拒绝。强制隐藏进一步尝试排除所选隐藏 Mod 对联机内容 hash 的影响，让额外安装这些 Mod 的本机也能尝试与未安装它们的玩家建房或入房。只打开强制隐藏不会自动选择隐藏项，需要先用小眼睛选择，或用大眼睛隐藏全部。强制隐藏以通过名单和 hash 的入房检查为目标，不保证房间、选人、开局、战斗、存档重连的实际兼容性。不同步、断连和内容解析失败由玩家自行承担。

示例：双方都安装 A，本机额外安装 B。关闭 B 的小眼睛并开启强制隐藏后，本机将尝试按 A 的名单和数据库 hash 握手。加入原版房间时，可同时开启大眼睛和强制隐藏。

**重要边界**：隐藏后的可见 Mod 及其内容仍需与对端一致。隐藏不等于卸载，也不会补齐对方独有的内容或跨游戏版本兼容。额外内容可能已经改变共同模型的网络编号和编码位宽，因此即使未使用隐藏内容，也可能在选人或开局时失败。

## 支持范围

| 游戏协议 | 普通隐藏 | 强制隐藏 |
|---|---|---|
| 现代 PeerVersionInfo 协议（0.111.0 Build24724944、0.113.0 Build26625880、0.114.0 Build26909018、0.115.0 Build27301894） | 支持 | 按 API 能力及实时 hash 自校验启用 |
| 旧 InitialGameInfoMessage 协议（包括 0.107.1） | 保留 | 不支持，按钮显示不可用 |

现代强制模式先用完整本地数据重算并核对原生 hash；若强制隐藏无法完成，已过滤的名单仍然有效，内容校验值保持原值。建房或入房时会提示原因；悬停在模组列表顶部可回看上次结果。不会吞掉真正的版本不一致检查。

## 安装与配置

将发行包内的 ModListHider 文件夹放到游戏 mods 目录。DLL 与 mod_manifest.json 为必需文件，不依赖 PCK。启用 Mod 后进入模组管理页设置。原配置继续兼容，新开关默认关闭。

配置位于游戏用户目录的 ModListHider/hidden_mods.json：

~~~json
{
  "hidden_mods": ["ExampleModId"],
  "vanilla_mode": false,
  "force_hide_enabled": false,
  "debug_mode": false
}
~~~

保存通过临时文件原子替换；坏 JSON 保留上次有效的内存配置。握手捕获自己的设置快照，已建立的连接不随 UI 修改而变动。

## 构建与验证

.NET 9 / Godot.NET SDK 4.5.1 / Harmony 2.3.3。

~~~powershell
dotnet build .\ModListHider.csproj -c Release
.\package-release.ps1
~~~

package-release.ps1 只构建并更新本地 staging 和 ZIP，默认不部署游戏、不启动游戏、不上传工坊。历史 build.ps1 带本机自动部署副作用，请按需使用。

独立 Godot 无窗口集成测试见 tests/Integration。它直接引用游戏 SDK 并调用真实 hash/握手实现，使用独立测试项目，不读取日常游戏存档。具体证据及未验收范围见源码仓的 docs/VALIDATION.md。

## 0.4.2 变更

隐藏全部只移除已加载模组的名称，保留 JML 等框架添加的联机功能标记。JML 功能启用时，其所属模组也会保持可见，逐项隐藏和强制隐藏同样遵守此规则。双方要使用多人快速 SL，请确保双方均启用该功能且协议兼容。与未启用该功能的朋友联机，请完全断开连接，在快速 SL 设置中关闭“启用多人快速 SL”再建房或加入。强制隐藏也会保留功能校验。无需安装 JML。

## 0.4.1 变更

- 按实际加载的 ID 与完整版本字符串匹配，兼容 v 前缀、预发布和构建标记，以及非标准版本。
- 强制隐藏失败时保留普通名单隐藏并显示原因。内容仍不一致时，游戏可能继续提示版本不匹配。
- 总控移至模组列表上方，长名称省略显示，悬停小眼睛可查看全名。全部隐藏时小眼睛统一闭合，点击“恢复逐项”取回原有选择。

## 0.4.0 变更

- 新增强制隐藏总开关，旧配置默认关闭。
- 现代握手改接 PeerVersionInfo.LocalDefault，统一处理两类名单与投影 hash。
- 重算遵循游戏真实 ContentSorter 顺序，覆盖模型、保存属性和纪元；先自校验再替换。
- 维持完整本地模型、NetId 映射、原生 Hash 和 manifest；不改写其他 Mod 文件。
- 旧协议继续普通名单过滤，明确不支持强制模式。
- 不再编译游戏类型占位符；反射只从实际 sts2 程序集解析类型。

---

# MP Mod Hider — English

**Version 0.4.2.** Hide all keeps feature checks such as JML’s multiplayer Quick SL marker. Active JML features keep their mods visible even with individual or forced hiding. Enable compatible multiplayer Quick SL on both ends or disconnect fully and turn it off before reconnecting. JML is optional.

Hide selected mods from multiplayer handshake lists while keeping them active locally.

- Small eyes select individual mods; the large eye hides all mods.
- **Force Hide**, off by default, also projects the model database hash without selected hidden content on supported modern builds.
- Settings apply to the next host/join attempt. Existing connections keep their captured identity.

Ordinary hiding only removes mod names; an extra gameplay/content mod can still cause a content-hash rejection. Force Hide also attempts to exclude the selected hidden mods from the advertised content hash, allowing host/join attempts with players who lack them. The switch alone does not select mods: first use the small eyes, or the large eye for all. Both peers must still agree on the remaining visible content. Force Hide attempts to pass list/hash checks; it does not guarantee a functioning lobby, character selection, run, save or reconnect. Players accept responsibility for desyncs and disconnects. Extra local content can shift shared model network IDs or bit widths even when the extra content is never used.

Modern support is capability-checked and requires reconstructed unfiltered hash to equal the native hash. If projection fails, filtered lists stay in effect with the original hash. A notice explains the failure. Hover over the toolbar for the last result. Individual eyes use exact loaded manifest IDs and raw versions. Hide all temporarily locks the row controls and preserves your choices. Genuine game-version mismatches remain rejected. The 0.107.1 legacy protocol retains list-only hiding.

Copy the release's ModListHider folder into the game's mods folder and enable the mod. The config adds force_hide_enabled to the existing hidden_mods.json, defaulting to false. No PCK is required. See docs/VALIDATION.md in the source repository for evidence and the remaining runtime acceptance scope.
