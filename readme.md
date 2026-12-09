# CradleNoels

Alice in Cradle 的多人联机 mod。
Multiplayer mod for Alice in Cradle.

- 游戏版本 / Game version: 0.30i
- 需要 / Requires: CradleLoader
- 状态：开发中 / Status: in development

## 安装 / Install

把 `aaaa.cradlenoels.cmod` 放进游戏目录的 `Mods` 文件夹。
Put `aaaa.cradlenoels.cmod` into the game's `Mods` folder.

## 构建 / Build

`dotnet build CradleNoels.csproj`：编译后会打出 `.cmod` 包。游戏目录取自 CradleToolkit 的设置（`%LOCALAPPDATA%\CradleToolkit\aic_path.txt`）。
`dotnet build CradleNoels.csproj` builds the `.cmod` package. The game folder comes from the CradleToolkit setting (`%LOCALAPPDATA%\CradleToolkit\aic_path.txt`).

## 许可证 / License

[LGPL-3.0](LICENSE)
