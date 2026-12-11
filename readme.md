# CradleNoels

[English](#english) · [简体中文](#简体中文)

## English

A multiplayer mod for Alice in Cradle: fight each other or fight monsters together on the same battlefield.

- Game version: 0.30i
- Requires: [CradleLoader](https://cradleofstella.com/) 1.1.0 or later

### Features

- **Rooms**: open Multiplayer on the title screen to host a room (default port 47210) or join one by IP. Choose Edit to change your nickname, its background and your character palette. The host starts once everyone is ready.
- **Modes**: PvP, PvE and PvPvE. PvP and PvPvE play in teams (picked by players or balanced at random) or free-for-all.
- **Matches**: the host sets the rounds, map rotation, weather, loadouts and starting stats. Each round starts after a 5-second countdown and lasts 180 seconds, and the danger level rises from round to round. Downed players can be revived by teammates; eliminated players spectate.
- **Enemies**: PvE and PvPvE spawn enemies from the host only, spread them evenly, or let every player spawn their own. Enemies can be set to attack only their own player; other players' enemies then show faded but can still be hit.
- **Simulated battles**: a room can open a simulation lobby, lay out the battlefield with the game's own simulation editor and fight there together.
- **Results and chat**: a result window follows every round with the scores; the next round starts once everyone confirms, and the last one lists every round and each player's totals. Chat is available in the lobby, during the match and on the result page.
- When the host starts a match, the rules are saved to `BepInEx/config/CradleLoader/CradleNoels/room.json` under the game folder and reused for the next room.

### Install

1. Install [CradleLoader](https://cradleofstella.com/) 1.1.0 or later.
2. Download `aaaa.cradlenoels.cmod` from [Releases](https://github.com/AAAA9731/CradleNoels/releases) and put it into the game's `Mods` folder. Every player needs the same version.

### Build

`dotnet build CradleNoels.csproj` builds the `.cmod` package. The game folder comes from the CradleToolkit setting (`%LOCALAPPDATA%\CradleToolkit\aic_path.txt`).

For Loader development, use `-p:CradleLoaderAssembly=<dll path>` to reference a build for the same game version.

### Thanks

Special thanks to [CharaDrinkTea255](https://github.com/CharaDrinkTea255), the other original contributor to this project.

### License

[LGPL-3.0](LICENSE)

CradleNoels references [LiteNetLib 2.1.5](https://github.com/RevenantX/LiteNetLib/releases/tag/2.1.5) as an external [DLL](Libs/LiteNetLib.dll) built for Unity Mono, under the [MIT license](About/LiteNetLib.LICENSE.txt).

---

## 简体中文

Alice in Cradle 的多人联机模组：和朋友一起在同一个战场上对战、打怪。

- 游戏版本：0.30i
- 需要：[CradleLoader](https://cradleofstella.com/zh/) 1.1.0 或更新版本

### 功能

- **房间**：在标题画面打开 Multiplayer，创建房间（默认端口 47210）或输入 IP 加入。「编辑」里可以改昵称、昵称背景和角色配色。所有人准备后由房主开始。
- **模式**：PvP、PvE、PvPvE。PvP 和 PvPvE 可以分阵营（自选或随机均分），也可以各自为战。
- **对局**：房主配置轮次、地图轮换、天气、携带物品和初始状态。每轮 5 秒倒计时后开战，限时 180 秒，危险度逐轮上升。倒地的玩家可以由队友救起，出局后观战。
- **敌人**：PvE 和 PvPvE 可以选择仅房主刷怪、智能平均或各自刷怪；可以让怪只攻击本端玩家，别人的怪显示为半透明，但仍然可以打。
- **模拟战**：房间里可以进入模拟战大厅，用游戏自带的模拟战编辑器布置战场后一起开战。
- **结算与聊天**：每轮结束弹出结算窗口，显示战绩，所有人确认后进入下一轮；最后一轮列出各轮结果和个人合计。大厅、对局和结算都可以聊天。
- 房主开始对局时，规则会保存到游戏目录下的 `BepInEx/config/CradleLoader/CradleNoels/room.json`，下次开房自动沿用。

### 安装

1. 安装 [CradleLoader](https://cradleofstella.com/zh/) 1.1.0 或更新版本。
2. 从 [Releases](https://github.com/AAAA9731/CradleNoels/releases) 下载 `aaaa.cradlenoels.cmod`，放进游戏目录的 `Mods` 文件夹。所有玩家要装同一个版本。

### 构建

`dotnet build CradleNoels.csproj`：编译后会打出 `.cmod` 包。游戏目录取自 CradleToolkit 的设置（`%LOCALAPPDATA%\CradleToolkit\aic_path.txt`）。

联调 Loader 源码时，可以用 `-p:CradleLoaderAssembly=<dll路径>` 直接引用同游戏版本的构建产物。

### 致谢

特别感谢 [CharaDrinkTea255](https://github.com/CharaDrinkTea255)，本项目原本的另一位贡献者。

### 许可证

[LGPL-3.0](LICENSE)

CradleNoels 以外部 [DLL](Libs/LiteNetLib.dll) 的形式引用了为 Unity Mono 构建的 [LiteNetLib 2.1.5](https://github.com/RevenantX/LiteNetLib/releases/tag/2.1.5)，其许可证为 [MIT](About/LiteNetLib.LICENSE.txt)。
