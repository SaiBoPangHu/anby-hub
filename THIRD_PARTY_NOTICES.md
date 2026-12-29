# 第三方软件、数据源与素材归属

Anby Hub 2.1.1 · [中文首页](README.md) · [本项目许可证](LICENSE)

本文件区分仓库内已有的代码与素材、构建时所用的工具和原生组件、运行时由使用者自行准备的程序，以及可选在线服务。某项列在这里不代表源码仓库提供它的安装包。修改或分发时请同时保留对应原始声明。下列版本依据项目文件与实际还原依赖核对，依赖升级时应重新审查。

## MIT 许可适用范围

[MIT 许可](LICENSE)适用于 SaiBoPangHu 在 Anby Hub 中贡献的原创程序代码。第三方软件、字体和图标沿用各自的许可。角色、美术、标志和商标不在本项目的 MIT 许可范围内。分发时请同时保留本说明和上游许可。

### Scope of this notice

This grant covers original software contributions to Anby Hub by the
copyright holder above. Third-party software, fonts and icons retain their
own copyright and license notices. In particular, PhoneBox is copyright
(c) 2026 Ersin KOÇ and is used under the MIT license in upstream/LICENSE.

Character artwork, character designs, related illustrations, logos and
trademarks are excluded from this grant. No ownership of third-party
characters or endorsement by their rights holders is claimed. See
THIRD_PARTY_NOTICES.md for provenance and component-specific notices.

## 1. 直接继承与改造

| 项目 | 贡献与使用范围 | 版权、许可证及核对入口 |
| --- | --- | --- |
| [PhoneBox v0.13.4](https://github.com/ersinkoc/phonebox/tree/v0.13.4) | Windows Agent、Android 原生外壳、浏览器及手机 Web 面板、配对、传输、媒体和设备集成。当前仓库的 `upstream` 子树经过修改和裁剪，不能直接替代上游整棵源代码树 | Copyright (c) 2026 Ersin KOÇ，MIT。[随附原文](upstream/LICENSE) · [上游发行页](https://github.com/ersinkoc/phonebox/releases/tag/v0.13.4) |
| [AnbyPet](https://github.com/SaiBoPangHu/anby) | 同一作者维护的独立 Windows 桌宠。移植角色交互、任务监测、额度与采帧逻辑，再为 Hub 的单实例、模块启停和共享工作台改造 | 独立版本和素材边界以其仓库对应版本为准。本仓库新增的程序贡献见 [LICENSE](LICENSE) |
| [PhoneBox DSH bridge](https://github.com/ersinkoc/phonebox/tree/v0.13.4/dsh-plugin) | 上游可选 DeepSeek Harness 桥接包。主功能的只读 AI 工作台与此可选桥接功能相互独立 | MIT，随 PhoneBox 保留。[包元数据](upstream/dsh-plugin/package.json) |
| [backlit](https://github.com/VedSoni-dev/backlit) | 上游 PhoneBox 同步歌词组件的 Lyric 样式参考 | Copyright (c) 2026 VedSoni-dev，MIT。[原始说明](upstream/agent/PhoneBox.Agent/THIRD-PARTY-NOTICES.txt) |
| [satellite.js v6.0.1](https://github.com/shashwatak/satellite-js/tree/6.0.1) | 手机端 [SGP4 代码](upstream/android/app/src/main/assets/www/sgp4.js) 对 ISS 轨道做本地传播，过境及光照筛选见 [iss.js](upstream/android/app/src/main/assets/www/iss.js) | Copyright (C) 2013 Shashwat Kandadai, UCSC Jack Baskin School of Engineering，MIT。[随附原文](upstream/android/app/src/main/assets/www/sgp4-LICENSE.md) |

Anby Hub 额外实现 Windows 托盘与模块管理、控制中心、AI 状态与提醒、共享帧率、设备联动和 Android 专用横屏页面。手机构建保留上游原生核心，替换界面资源、名称、版本及图标，以独立密钥签名。相关代码见 [BuildPanel.java](android-build/BuildPanel.java) 和 [上游 Android 项目](https://github.com/ersinkoc/phonebox/tree/v0.13.4/android)。

## 2. Windows 依赖

[PhoneBox 原始第三方声明及许可全文](upstream/agent/PhoneBox.Agent/THIRD-PARTY-NOTICES.txt) 已保留。其版本号反映上游撰写该文件时的清单。本版直接依赖以 [PhoneBox.Agent.csproj](upstream/agent/PhoneBox.Agent/PhoneBox.Agent.csproj) 为准。下表包含主要传递依赖。特别注意，QRCoder、Microsoft.Data.Sqlite 和 SQLitePCLRaw 版本已有变化，另含 ZstdSharp.Port。

| 名称及版本 | 用途 | 版权与许可 |
| --- | --- | --- |
| [.NET Runtime](https://github.com/dotnet/runtime)、[ASP.NET Core](https://github.com/dotnet/aspnetcore)、[WinForms](https://github.com/dotnet/winforms) 10、[C#/WinRT](https://github.com/microsoft/CsWinRT) | 自包含运行时、本机服务、桌面窗口与 Windows API 投影 | .NET Foundation and Contributors / Microsoft Corporation，MIT。运行时附带的其他版权声明同样适用 |
| [QRCoder](https://github.com/Shane32/QRCoder) 1.10.0 | 配对二维码 | Copyright © 2013–2025 Raffael Herrmann、© 2024–2025 Shane Krueger，MIT |
| [MQTTnet](https://github.com/dotnet/MQTTnet) 5.2.0.1603 | PhoneBox 的可选 MQTT 支持 | .NET Foundation and Contributors，MIT |
| [MailKitLite](https://github.com/jstedfast/MailKit)、[MimeKitLite](https://github.com/jstedfast/MimeKit) 4.18.1 | 邮件协议和 MIME 内容处理 | .NET Foundation and Contributors，MIT |
| [NAudio](https://github.com/naudio/NAudio) 3.3.0，含 Core、Midi、Wasapi、WinMM | 音频控制与应用请求的播放频谱 | Mark Heath，MIT，原文见上游声明 |
| [Microsoft.Data.Sqlite / Core](https://github.com/dotnet/efcore) 10.0.16 | SQLite 数据访问 | Microsoft Corporation，MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCLRaw) 2.1.14 | SQLite 桥接和 e_sqlite3 原生依赖装载 | Copyright 2014–2024 SourceGear, LLC，Apache-2.0。许可全文见上游声明 |
| [SQLite](https://sqlite.org/copyright.html) | e_sqlite3 内置的数据库引擎 | SQLite 项目说明其核心处于公有领域 |
| [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) 0.8.6 | 上游 DSH 的 Zstandard 数据读取 | Copyright Oleg Stepanischev 2025，MIT。[NuGet 包](https://www.nuget.org/packages/ZstdSharp.Port/0.8.6) |
| [System.Numerics.Tensors](https://www.nuget.org/packages/System.Numerics.Tensors/9.0.0) 9.0.0 | 数值运算传递依赖 | Microsoft Corporation，MIT |

此处标为 MIT 的组件使用各自的版权行及 MIT 条文。标准 MIT 条文见 [LICENSE](LICENSE) 和 [上游声明](upstream/agent/PhoneBox.Agent/THIRD-PARTY-NOTICES.txt)，本项目对角色图像的排除条款不改变这些组件的许可。发布二进制时还应核对实际 SDK、运行时和 NuGet 包中的 LICENSE、NOTICE、ThirdPartyNotices 及原生依赖所附声明。

## 3. 外部运行组件、Android 和开发工具

| 项目 | 集成位置与说明 |
| --- | --- |
| [Intel PresentMon v2.6.0](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.0) | Windows 游戏帧间隔。Copyright (C) 2017–2024 Intel Corporation，MIT。用户自行准备 x64 CLI。若再分发该组件，应保留其发行包中的许可与版权声明 |
| [Android SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) | 支持 ADB 设备枚举、USB 通道和已授权的自动拉起。请从官方渠道自行取得，遵循 [Android SDK 协议](https://developer.android.com/studio/terms) 和工具包自带的第三方声明 |
| [Android SDK Build Tools](https://developer.android.com/tools/releases/build-tools) · [AAPT2](https://developer.android.com/tools/aapt2) · [apksig](https://android.googlesource.com/platform/tools/apksig/) | 资源编译、APK 签名与检查。以本仓库构建脚本指定的版本为准 |
| [AndroidX WebKit](https://developer.android.com/jetpack/androidx/releases/webkit) 1.12.1 | PhoneBox 官方 APK 的原生依赖，版本见 [上游 Gradle 配置](https://github.com/ersinkoc/phonebox/blob/v0.13.4/android/app/build.gradle.kts)。系统 WebView 由设备提供 |
| [PowerShell](https://github.com/PowerShell/PowerShell) · [OpenJDK](https://openjdk.org/) · [Python](https://www.python.org/) | 开发环境的编排、Android 打包及资源处理 |
| [Node.js](https://nodejs.org/) · [Playwright](https://github.com/microsoft/playwright) · [Chrome](https://www.google.com/chrome/) | 前端回归测试，使用者自行安装，不是 Windows 主程序的日常运行条件 |

## 4. 图标与字体

- [Lucide](https://lucide.dev/license) 与 [Feather](https://github.com/feathericons/feather) 的部分图标用于本机页面及手机界面。Lucide 贡献部分依 ISC，Feather 衍生部分依 MIT，版权归 Lucide Contributors、Cole Bemis 等原作者。代码中保留 [电脑端内嵌声明](windows/center/index.html) 与 [手机端内嵌声明](upstream/android/app/src/main/assets/www/main.js)。
- 三款字体随上游面板保留，均使用 SIL Open Font License 1.1。分发字体时请同时附上各自的版权与许可文本，并遵守适用的保留字体名称条款。

| 字体 | 归属与原文 |
| --- | --- |
| [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) | Copyright 2020 The JetBrains Mono Project Authors · [OFL](upstream/android/app/src/main/assets/www/fonts/OFL-JetBrainsMono.txt) |
| [Share Tech Mono](https://fonts.google.com/specimen/Share+Tech+Mono) | Copyright (c) 2012 Carrois Type Design, Ralph du Carrois · [OFL，保留名称 Share](upstream/android/app/src/main/assets/www/fonts/OFL-ShareTechMono.txt) |
| [VT323](https://fonts.google.com/specimen/VT323) | Copyright 2011 The VT323 Project Authors · [OFL](upstream/android/app/src/main/assets/www/fonts/OFL-VT323.txt) |

## 5. 天气、轨道及可选本机服务

- 天气预报由 [Open-Meteo](https://open-meteo.com/en/docs) 提供，使用最佳匹配模型，必要时尝试其 ECMWF 模型接口，再使用 [wttr.in](https://wttr.in/) 作为另一来源。感谢 [chubin/wttr.in](https://github.com/chubin/wttr.in)。接口数据的署名和再利用条件与项目代码许可分开。Open-Meteo 的免费服务面向非商业用途，参见 [服务条款](https://open-meteo.com/en/terms)。本项目对时刻、单位、图形和摘要进行了整理。
- 国际空间站轨道数据来自 [CelesTrak GP](https://celestrak.org/NORAD/documentation/gp-data-formats.php)，目标为 NORAD 25544。计算参考 [CelesTrak 坐标系介绍](https://celestrak.org/columns/v04n03/) 和 [美国海军天文台太阳位置近似算法](https://aa.usno.navy.mil/faq/sun_approx)。
- [OpenAI Codex](https://openai.com/codex/) 与 [Google Antigravity](https://antigravity.google/) 由各自供应商提供。本项目在用户自己的登录环境下集成任务与额度信号，未随仓库提供这些产品、账号或额度。NVIDIA 显卡及驱动工具由用户的驱动环境提供。
- 原版 PhoneBox 的高级设置保留了更多可选集成。启用前请查看该集成的说明、数据流和服务条款。本仓库引用其适配代码不等同于打包对应服务。

## 6. 角色、图像与商标

安比·德玛拉是 [《绝区零》](https://zenless.hoyoverse.com/) 中的角色。项目使用的安比同人表现包括桌宠角色帧与道具、手机插图、启动图标、控制中心图标及其他嵌入美术资源。游戏角色、原设与相关商标权利归各自权利人所有。仓库的 MIT 授权不包含这些美术资源和标志，也不授予第三方角色或品牌的使用权。计划另行发布或商业使用时，请核实相应授权或换成自己有权使用的素材。

本项目是独立开发的非官方工具。列出原作者和服务商是为了说明来源，不表示任何赞助、认证或官方认可。
