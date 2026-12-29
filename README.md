# 安比助手 · Anby Hub

**把一台闲置 Android 手机变成桌面状态屏，把桌宠、游戏帧率和 AI 工作台放进同一个 Windows 程序。**

Windows x64 · Android 横屏 · USB 优先 · 可选局域网 · 版本 2.1.1

**[下载 Windows x64 便携包](https://github.com/SaiBoPangHu/anby-hub/releases/download/v2.1.1/AnbyHub-v2.1.1-windows-x64.zip)** · [两端源码与 SHA-256](https://github.com/SaiBoPangHu/anby-hub/releases/tag/v2.1.1) · [构建 Android 伴侣](docs/BUILD.md#3-android-伴侣)

完整解压后运行 AnbyHub.exe。只养桌宠可以跳过手机配置。连接手机需另备 Platform-Tools 并为 Android 伴侣自行签名，帧率监测需另备 PresentMon。详见[组件放置方法](docs/BUILD.md#2-usb-和帧率组件)。

[首次使用](docs/GUIDE.md) · [从源码构建](docs/BUILD.md) · [工作原理](docs/ARCHITECTURE.md) · [权限与隐私](docs/PRIVACY.md) · [回归与实机验证](docs/TESTING.md) · [第三方归属](THIRD_PARTY_NOTICES.md)

> 这是为个人桌面环境开发的非官方同人项目。副屏显示助手提供的卡片、状态和操作按钮，不能把 Windows 窗口像拖到第二台显示器那样拖到手机上。真机开发以 OPPO A96 5G、横屏 2400 × 1080 为主。

## 先选适合你的项目

| 项目 | 适合谁 | 运行方式 |
| --- | --- | --- |
| [AnbyPet 独立桌宠](https://github.com/SaiBoPangHu/anby) | 只想在 Windows 上养一只安比、查看状态或查找独立版历史版本 | 使用独立桌宠的程序和配置 |
| **[Anby Hub 融合版](https://github.com/SaiBoPangHu/anby-hub)** | 想同时管理桌宠、Android 副屏和 AI 工作台，或随时切换开关 | 启动一个 Windows 主程序，按需安装手机伴侣 |

两个项目各自维护版本。Hub 已经包含桌宠代码，不依赖独立版的安装目录。初次尝试时请先退出其他版本的桌宠和 PhoneBox 服务，以免出现两个托盘图标、端口占用或重复采集。

## 可以怎样用

| 情景 | 电脑侧 | 手机侧 |
| --- | --- | --- |
| 日常桌面 | 桌宠待机、走动、响应交互，托盘管理显示与隐藏 | 查看时钟、天气、系统负载与首页卡片 |
| 专注工作 | 用电脑本地时间统一每日便签的重置日 | 选 15、25 或 45 分钟专注，完成两项日常后转到空间站过境 |
| 听音乐 | 读取系统媒体会话，显式开启频谱后采集默认输出设备的频段强度 | 播放控制与频谱绘制合在音乐中心，离页停止订阅 |
| 玩游戏 | 按前台程序识别游戏，桌宠和副屏共用一个 PresentMon 采集器 | 自动进入游戏页，查看 FPS、帧时间与曲线，可主动开始分段统计 |
| 跑 AI 任务 | 在工作台查看 Codex 和 Antigravity 的状态、额度、重置时间和近期变化 | 绑定的 USB 手机显示摘要和待办角标，点开后可返回原页 |
| 暂离电脑 | 根据电脑键鼠空闲时间调暗，拔线后释放手机订阅。满足条件后暂停硬件轮询 | 手动进出时钟和计时器，拔线后可取消退出倒计时 |

## 快速开始

1. **只看源码**。Windows 主程序从 [Hub.cs](upstream/agent/PhoneBox.Agent/Hub.cs) 进入，桌宠和工作台逻辑在 [Pet](Pet)，手机界面入口见 [a35.js](upstream/android/app/src/main/assets/www/a35.js)。为兼容既有配置，代码保留 `a35-` 页面标识。
2. **准备电脑端**。可使用上方的便携包。自行编译时请依照 [构建说明](docs/BUILD.md) 准备 .NET 10 工具链并发布 Windows 程序。保留整个输出目录。USB 和游戏帧率另需准备 Android SDK Platform-Tools 和 Intel PresentMon。仅使用桌宠时可以停用副屏。
3. **运行**。双击输出目录中的 `AnbyHub.exe`，在「总览」选择桌宠、副屏或两者。「副屏 → 详细设置」打开本机面板配置。窗口关闭后，启用的模块仍在托盘运行。
4. **安装可选手机端**。构建脚本使用 [PhoneBox v0.13.4 的官方 Android 包](https://github.com/ersinkoc/phonebox/releases/tag/v0.13.4) 作为原生核心，替换界面、清单信息和图标，使用你自己的密钥重新签名。公开树不提供开发者私钥。**与 PhoneBox 使用同一包名，异签名不能直接覆盖**。已有用户请先阅读 [安装与升级](docs/GUIDE.md#android-app)。
5. **连接个人手机**。开启 USB 调试，使用数据线，核对系统授权和电脑端设备信任。普通副屏连接成功后，若需要在手机上查看 AI 摘要，再按 [绑定工作台手机](docs/GUIDE.md#workbench-phone) 单独指定一台有线设备。

无需项目作者的账号、签名密钥或设备档案。天气、轨道下载和额度查询依赖各自的数据源。未配置时可跳过，普通桌宠和离线卡片仍能使用。

## 2.1.1 重点

- **跨端提醒**。默认打开待确认、低额度和 A96 前台优先，默认关闭任务结束提醒。剩余额度低于 20% 和 5% 时分档提醒。游戏、全屏、时钟与编辑期间避免弹出短提示。批准、停止和重试由电脑上的原应用处理。
- **单次采集，多处查看**。按需加载工作台子页，分块读取任务日志，手机离页释放界面和快照。重新订阅时先看本地有效额度。没有人在查看额度详情时，游戏期间暂缓新建外部额度查询进程。
- **可以独立启停**。关闭副屏可释放本机副屏服务，桌宠继续运行。关闭桌宠可单独保留手机与工作台。两者共享一个 Windows 进程，退出全部或主进程故障会同时停止。ADB、PresentMon 及额度工具可按需启动辅助进程。

性能变化受 WebView 版本、驱动、额度查询和预热时间影响。开发环境录得手机 PSS 下降，部分电脑场景的平均私有工作集仍有增加。[测试说明](docs/TESTING.md) 列出实测口径与局限。

## 项目来源和使用边界

- 感谢 **Ersin KOÇ** 的 [PhoneBox](https://github.com/ersinkoc/phonebox/tree/v0.13.4)。本项目基于其 Windows 代理、Android 原生应用、Web 面板及配对机制开发，保留 [原版 MIT 许可](upstream/LICENSE)。`upstream/` 含本项目的修改。
- 桌宠和部分 AI 监测逻辑源自 [AnbyPet](https://github.com/SaiBoPangHu/anby)。帧率来自 [Intel PresentMon](https://github.com/GameTechDev/PresentMon)，轨道计算使用 [satellite.js](https://github.com/shashwatak/satellite-js)。气象与轨道数据源、图标、字体及全部组件的引用见 [第三方声明](THIRD_PARTY_NOTICES.md)。
- 原创程序代码采用 [MIT](LICENSE)，详见[许可适用范围](THIRD_PARTY_NOTICES.md#mit-许可适用范围)。安比·德玛拉、相关角色设定、同人图像、标志与商标不包括在本项目的 MIT 授权内。本项目与《绝区零》、米哈游、HoYoverse、PhoneBox 及相关服务提供方均无官方合作或背书关系。

## 反馈与贡献

欢迎通过 [Issues](https://github.com/SaiBoPangHu/anby-hub/issues) 提交可复现的问题。请写明两个端的版本、操作系统、启用模块、连接方式、复现步骤、预期和实际结果。附图前请遮住设备序列号、会话内容、个人路径与账号信息。请勿上传 `Data`、`LocalCache`、签名文件或整份诊断包。修改功能时，请同时给出能复现改动的测试和新增依赖的来源。
