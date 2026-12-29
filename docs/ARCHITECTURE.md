# 运行架构与开发入口

[项目首页](../README.md) · [构建说明](BUILD.md) · [测试说明](TESTING.md)

## 一、模块边界

```mermaid
flowchart LR
    subgraph PC["Windows / AnbyHub.exe"]
      Hub["托盘 / 控制中心"]
      Pet["桌宠窗口"]
      AI["共享任务与额度调度"]
      FPS["共享帧率服务"]
      API["PhoneBox 代理及 Hub 扩展"]
      Hub --> Pet
      Hub --> API
      Hub --> AI
      Pet --> AI
      Pet --> FPS
      API --> AI
      API --> FPS
    end
    PM["PresentMon"] --> FPS
    Local["本地任务源 / 已登录的命令行工具"] --> AI
    Web["本机设置页面"] --> API
    API <-->|"USB 优先 / 可选局域网"| Phone["Android WebView"]
    Remote["天气与 ISS 轨道源"] --> API
```

`AnbyHub.exe` 是启动入口。桌宠和副屏是独立启停的功能模块，Windows 消息循环由 [Hub.cs](../upstream/agent/PhoneBox.Agent/Hub.cs) 维护。程序按当前用户与登录会话区分实例，后续命令通过限当前用户的命名管道发回主实例。部分查询工作者参数先于普通的单实例分发处理，避免唤起另一个控制中心。

| 使用状态 | 开启的主要能力 | 释放的内容 |
| --- | --- | --- |
| 两个模块都开启 | 共用托盘、工作台调度、帧率采集，提供 USB 和可选局域网连接 | 关闭对应视图后释放其订阅 |
| 仅桌宠 | 角色、桌宠交互、所需任务与帧率数据 | 副屏 HTTP 服务和该服务的 USB 管理，手机 AI 订阅 |
| 仅副屏 | 手机显示、快捷操作、受信手机的 AI 摘要与游戏页 | 桌宠窗口和桌宠持有的订阅 |
| 两个模块均停用 | 托盘与控制中心仍可用，可手动进入电脑工作台 | 没有其他订阅者时暂停额外 AI 查询 |
| 托盘退出全部 | 保存之前的功能选择 | 主进程、窗口和本次运行服务退出。其他软件共用的 ADB 服务可能继续存在 |

桌宠与副屏共享进程的取舍是更少的正常驻留程序以及共同的故障边界。ADB、PresentMon、查询工具和可选外部应用会产生单独进程。只计算 `AnbyHub.exe` 会漏掉这部分开销。

## 二、源码地图

下表的「代理」目录指 [upstream/agent/PhoneBox.Agent](../upstream/agent/PhoneBox.Agent)，「手机」指 [upstream/android/app/src/main/assets/www](../upstream/android/app/src/main/assets/www)。

| 想改什么 | 从哪里开始 |
| --- | --- |
| 窗口、托盘、命令与配置 | 代理 `Hub.cs`、`Center.cs`、`Center.Workbench.cs`、`Center.Reminders.cs`、`AppPaths.cs` |
| 副屏服务与接口 | 代理 `Program.cs`、`AnbyApi.cs`、`AnbyAccess.cs`、`AnbyDemand.cs`、`AnbyActivity.cs` |
| 配对、USB 和自动唤起 | 代理 `UsbLink.cs`、`UsbTrust.cs`、`AdbReverse.cs`、`AdbReverse.DeskUsb.cs`，手机 `a35-usb.js` |
| 默认布局与电脑端详细设置 | [windows/profile.template.json](../windows/profile.template.json) 与 [windows/center](../windows/center)。修改字段后也要核对配置读写与旧版本迁移 |
| 桌宠动画和交互 | [Pet](../Pet) 的 `DesktopPet.cs`、`PetAnimation.cs`、`PetDragMotion.cs`、`PetGaze.cs`、`PetFullBodyMotion.cs` 等 |
| 任务、额度与提醒 | [Workbench.cs](../Pet/Workbench.cs)、[AiBoard.cs](../Pet/AiBoard.cs)、[Reminders.cs](../Pet/Reminders.cs)、`AiTaskMonitor.cs`、`RolloutReader.cs`、`Quotas.cs` 和代理 `AiLink.cs` |
| 前台游戏与采帧 | 代理 `AnbyGames.cs`、`AnbyFrameMonitor.cs`、`SharedFrames.cs`，手机 `a35-frames.js` |
| 首页与互动 | 手机 `a35.js`、`a35-ui.js`、`a35.css`、`companion.js`、`companion-live.js`、`a35-ai.js` |
| 时钟、计时器与媒体 | 手机 `a35-timer.js`、`a35-media.js` 和代理 `AnbyTimer.cs`、`AnbyMedia.cs`、`AnbySpectrum.cs` |
| 天气与过境 | 代理 `AnbyWeather*.cs`、`AnbyOrbit.cs`，手机 `a35-weather.js`、`iss.js`、`sgp4.js` |

目录名 `upstream` 表示代码起源，其中包含本项目的改动。恢复原版或升级 PhoneBox 时，请先比较 Windows 代理、Web 资源、原生包接口和本地配置的差异。直接覆盖该目录会丢失改动。

## 三、任务、额度与跨端提醒

### 采集和调度

- 已启用的桌宠、可见的电脑工作台和手机订阅共用一份调度结果。任务监测使用本地状态和有限的日志尾部，按 64 KiB 分块读取，相关记录跨块时按需拼接。未知或超时状态不应被解释为已完成。
- Windows 主程序按需求调整额度轮询。查看详情时目标间隔为 60 秒，普通可见场景为 180 秒，低活跃场景为 300 秒。两个高开销外部查询串行调度并错峰，失败时退避。实际更新时间还受工具响应、系统负载和登录状态影响。
- 启动和重新订阅时先等本地 Antigravity 缓存读取完成。只有采集时间正常、仍在当前查询间隔内且额度窗口未过期的数据才用于暂缓查询。读取缓存本身不会延长原有效期。
- 游戏中没有主动查看额度详情时，暂缓开始新的高开销外部额度查询。已开始的查询允许完成，退出游戏后按照原间隔恢复。任务监测和已有本地缓存仍可工作。

### 手机端减量传输

[手机 AI 工作台](../upstream/android/app/src/main/assets/www/a35-ai.js) 与 [Windows 接口](../upstream/agent/PhoneBox.Agent/AiLink.cs) 复用认证后的 `POST /api/anby/report`。不要为查看工作台另开独立端口。

| 字段 | 语义 |
| --- | --- |
| `aiCap`、`aiAlerts` | 服务端声明工作台和提醒能力。手机首次连接或旧版对接时先按普通报告工作 |
| `ai=tasks` 或 `ai=quota` | 仅当控制页正在展示相应视图且未进入时钟时请求 |
| `aiSince` | 客户端已有快照的版本。不变时服务端可发回 `ai: null` 及最近核对时刻，保留现有快照 |
| `alertView` | `active` 接收当前页允许的提醒，`quiet` 静默，`off` 暂停。服务端同时参考手机页面、时钟、电脑前台和游戏状态 |
| `aiWaiting` | 待确认数量，供角标使用。进入页面不代表已处理 |
| `aiNotice` | 可选的一次性短提示，含去重编号、服务标识、事件类型和必要的额度窗口信息 |

心跳缺失约 15 秒时自动解除手机工作台订阅。手机切页、暂停、清除连接或切换主机时还会使旧请求结果失效。短提示仅在允许的首页发送，数字角标与短提示分开处理。接口使用字段白名单，不直接序列化电脑端的历史或日志对象。

### 一次提醒的判断顺序

1. 建立初次快照，避免把已有状态都当作新事件。
2. 比较任务与有效额度的变化，检查该事件的开关、是否已提示，以及是否进入新的额度周期。
3. 优先检查游戏、全屏和手机静默状态。若用户已经在工作台，则原位更新。
4. 在合格手机与已启用桌宠之间选择目标。切换设备时清除不再适用的临时提示，不重播已过期事件。
5. 等待确认的解除由新的有效来源状态决定。查看界面、退出界面或清空最近动态都不会代替用户批准。

## 四、帧率、媒体和硬件负载

[游戏识别](../upstream/agent/PhoneBox.Agent/AnbyGames.cs) 只看前台程序的进程名与映像路径。标准 Steam 库按 `steamapps\common` 路径匹配并排除 Wallpaper Engine、重分发程序、常见平台和崩溃处理器。其他游戏可通过场景规则配置名称。此判断是启发式，不能保证辨认任意启动器或模拟器。

[AnbyFrameMonitor](../upstream/agent/PhoneBox.Agent/AnbyFrameMonitor.cs) 合并桌宠和手机游戏页的需求，按实际前台 PID 选择目标。[SharedFrames](../upstream/agent/PhoneBox.Agent/SharedFrames.cs) 通过互斥量和本机共享内存协调采集，缓冲带会话、序号与采样时间的间隔批次。电脑显示读数，手机用有效帧间隔渲染曲线并计算统计。若切换 PID、重新开始会话或出现数据缺口，不能把旧批次接到新游戏上。检查状态本身不会延长游戏订阅。

普通硬件摘要按当前页面需求选择约 1 秒或 2 秒的周期。仅有以本地计算为主的页面订阅时，可减慢采样。音乐中心的频谱独立订阅，租期 4 秒，服务端上限每秒 12 帧。最后一个订阅结束后停止相应采集。手机负责合并频带与平滑绘图。手动退出、页面不可见和传输失效都要考虑释放。

## 五、版本兼容与日常开发

- 新增功能时先增加能力判断，再让客户端按需发送新字段。没有相应能力的旧端应继续完成普通报告、插拔、计时和普通副屏操作。
- 配置变更要同时更新默认模板、电脑设置页面、代理验证和手机读取逻辑。`a35-home`、`a35-game`、`a35-control` 是已存配置中的页面标识，用户可见设备型号与这些标识分开。
- 设备绑定和权限验证应由电脑侧执行。新增字段只暴露显示所需的最小数据。不要把本地服务对象、调试日志或完整命令输出直接传给手机。
- 变更后按 [回归清单](TESTING.md) 分别验证仅桌宠、仅副屏、同时启用、异常断开与恢复。前端模拟可以检验状态机，真机仍需单独验证 USB、锁屏和实际图形性能。
