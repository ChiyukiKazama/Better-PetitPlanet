# Better Petit Planet

为《星布谷地》国服 PC 端打造的轻量启动器。支持实时调整帧率、视野和镜头距离，也可以分别隐藏 UID、键位提示和右上角图标文字。使用 .NET 8 和 WinForms 开发。

> 当前仅适配国服 1.0.0 。启动器在游戏运行时修改进程中的数据，请自行了解游戏用户协议及相关风险。

## 下载与使用

从 GitHub Releases 或 Actions 构建产物中选择一个 Windows x64 版本。两个版本的功能相同，共用本机配置。

| 下载文件 | 使用方式 | 运行环境 |
| --- | --- | --- |
| `BetterPetitPlanet.exe` | 下载后直接运行 | 需要 [.NET 8 桌面运行时 x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0) |
| `BetterPetitPlanet-Portable-win-x64.zip` | 解压后运行包内唯一的文件 `BetterPetitPlanet-Portable.exe` | 已内置 .NET 桌面运行时 |

1. 点击“浏览”选择游戏目录里的 `PetitPlanet.exe`。
2. 勾选需要的功能，点击“启动游戏”并确认 Windows 管理员权限提示。如果游戏已在运行，可以连接到同一路径的游戏进程。
3. 保持启动器运行。拖动滑块或直接输入数值，按回车或点击输入框外即可保存。关闭功能或正常退出面板时，启动器会尝试恢复仍由它控制的数值，游戏保持运行。

首次使用时所有选项默认关闭。使用 `--preview` 参数可以预览面板，不写入设置、不启动游戏、不收至托盘。

## 游戏设置

| 功能 | 说明 |
| --- | --- |
| 解除帧率限制 | 61–360 FPS，预设 120 FPS |
| 自定义视野 | 垂直 FOV 1–179°，预设 45° ；游戏原始视野为 30° |
| 自定义镜头距离 | 1–1000%，预设 150% ；100% 对应游戏原始距离 |
| 隐藏 UID | 隐藏匹配到的 UID 控件 |
| 隐藏键位提示 | 隐藏主界面的按键提示和左下角“显示鼠标”文字，保留功能按钮 |
| 隐藏右上角图标文字 | 仅隐藏顶部功能入口的说明文字，保留图标和角标 |

检测到对话、剧情、拍照等特殊场景时，启动器会暂停镜头调整。返回普通场景后，若确认是之前的跟随镜头且原始参数一致，视野和距离会在约 0.32 秒内平滑恢复到自定义值。首次启用或游戏更换镜头时，仍需等待镜头稳定。

部分场景可能识别不准，极端参数可能造成穿模、变形或遮挡。遇到异常请先关闭镜头调整，必要时重启游戏。

## 启动选项

两个选项独立保存，下次打开启动器时生效。它们不会创建 Windows 开机启动项。

- **自动启动游戏**会启动或连接游戏，仍可能出现管理员权限提示。
- **自动最小化至托盘**会将面板收至系统托盘。两项都开启时，启动或连接成功后进入托盘。点击托盘图标恢复面板，右键可以退出启动器。

## 设置与排查

配置保存在 `%LOCALAPPDATA%\BetterPetitPlanet\settings.json`。同目录的 `scene.log` 记录最近一次使用相关功能时的界面节点和状态变化。反馈问题时请注明游戏版本和复现步骤，分享日志前请检查内容。

启动器会核对游戏主程序、UnityPlayer 和 GameAssembly 的文件指纹。游戏更新后若提示版本不兼容，请改用官方启动器并等待适配。

## 从源码构建

安装 .NET 8 SDK，在 Windows 上从项目根目录运行以下命令。默认发布标准版，第二条命令发布 Portable 版。

```powershell
dotnet publish BetterPetitPlanet.csproj -c Release
dotnet publish BetterPetitPlanet.csproj -c Release -p:PublishProfile=Portable
```

输出位于 `dist\v0.3.0\Standard\` 和 `dist\v0.3.0\Portable\`。[GitHub Actions](.github/workflows/build.yml) 会在推送、拉取请求或手动触发时并行构建并上传两份产物。

## 致谢

- 感谢 [PetitPlanet_fps_unlock](https://github.com/AizawaHikaru233/PetitPlanet_fps_unlock) 提供的《星布谷地》解帧思路，以及简洁的启动面板和托盘交互参考。
- 感谢 [芙芙启动器（FufuLauncher）](https://github.com/FufuLauncher/FufuLauncher) 的界面设计与功能组织思路，以及 [UnlockerIsland](https://github.com/FufuLauncher/FufuLauncher.UnlockerIsland) 展示的特殊运镜处理方式。

## 许可证

本项目按 [GNU GPL 第 3 版（GPL-3.0-only）](LICENSE) 发布。两个版本的 EXE 均嵌入项目许可证和[第三方版权及许可声明](THIRD-PARTY-NOTICES.txt)。Portable 版还嵌入了 .NET 运行时的第三方声明。

