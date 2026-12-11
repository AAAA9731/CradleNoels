# CradleNoels

Alice in Cradle 的多人 Mod，房间支持 PvP、PvE 和 PvPvE 三种主模式。
A multiplayer mod for Alice in Cradle with PvP, PvE and PvPvE room settings.

在标题画面打开 Multiplayer，选择创建或加入房间。房主可以配置主模式、轮次、地图和携带物品，PvE 和 PvPvE 还支持配置敌人生成。在 PvP 和 PvPvE 中，房主可设置阵营数量，并选择玩家自选或随机均分。自选时点自己玩家行的阵营按钮即可换队。「编辑」里可以修改昵称、昵称背景和角色配色。昵称背景留空时，主机会随机分配颜色。所有客户端准备后，房主可以开始游戏。目前同步到开局状态，战斗进图仍在开发中。

Open Multiplayer on the title screen to host or join a room. The host configures the game mode, round order, maps and loadouts, as well as enemy spawns in PvE and PvPvE. In PvP and PvPvE, the host chooses the number of teams and allows players to pick their own team or assigns balanced teams at random. When team selection is open, click the team on your own row to switch. Choose Edit to change your nickname, its background or your character palette. An empty background field uses a random color assigned by the host. Once all guests are ready, the host can start the match. The lobby synchronizes the start, with battlefield entry still in development.

房主开始游戏时，最终对局配置写入游戏目录下的 `BepInEx/config/CradleLoader/CradleNoels/room.json`。所有客户端在进入开局状态前应用同一份 JSON。房主下次创建房间会自动读取这份配置，并为新对局生成随机种子。

When the host starts a match, CradleNoels saves the final rules to `BepInEx/config/CradleLoader/CradleNoels/room.json` under the game folder. Each client applies the same JSON before entering the started state. The host's next room reuses these settings with a fresh match seed.

- 游戏版本 / Game version: 0.30i
- 需要 / Requires: CradleLoader 1.1.0+
- 状态：开发中 / Status: in development

## 安装 / Install

把 `aaaa.cradlenoels.cmod` 放进游戏目录的 `Mods` 文件夹。
Put `aaaa.cradlenoels.cmod` into the game's `Mods` folder.

## 构建 / Build

`dotnet build CradleNoels.csproj`：编译后会打出 `.cmod` 包。游戏目录取自 CradleToolkit 的设置（`%LOCALAPPDATA%\CradleToolkit\aic_path.txt`）。
`dotnet build CradleNoels.csproj` builds the `.cmod` package. The game folder comes from the CradleToolkit setting (`%LOCALAPPDATA%\CradleToolkit\aic_path.txt`).

联调 Loader 源码时，可以用 `-p:CradleLoaderAssembly=<dll路径>` 直接引用同游戏版本的构建产物。
For Loader development, use `-p:CradleLoaderAssembly=<dll path>` to reference a build for the same game version.

## 许可证 / License

[LGPL-3.0](LICENSE)

CradleNoels references [LiteNetLib 2.1.5](https://github.com/RevenantX/LiteNetLib/releases/tag/2.1.5) as an external [DLL](Libs/LiteNetLib.dll) built for Unity Mono. [MIT license](About/LiteNetLib.LICENSE.txt)
