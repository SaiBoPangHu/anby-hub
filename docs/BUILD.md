# 从源码构建 Anby Hub 2.1.1

从仓库根目录在 Windows x64、PowerShell 7.2 或更高版本下执行以下示例。只用桌宠时完成第 1 节即可。连接手机还需第 2、3 节。AI 摘要需要额外执行第 4 节。初次尝试建议在普通用户可写的目录操作。构建脚本不会替你修改系统设置、安装应用、添加自启动或信任手机。

## 1. Windows 主程序

### 依赖及发布

- 安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，验证所用版本为 10.0.405。请用 SDK，只有运行时无法编译。机器同时安装多个大版本时，可为当前工作目录选择 .NET 10 SDK。
- 首次还原需要能访问 NuGet 源或已有的包缓存。依赖声明在 [PhoneBox.Agent.csproj](../upstream/agent/PhoneBox.Agent/PhoneBox.Agent.csproj) 与 [Pet.csproj](../Pet/Pet.csproj)。
- 当前公开构建面向 `net10.0-windows10.0.19041.0` 和 `win-x64`。仓库包含上游 Unix 源文件供追溯，Hub 未验证其他平台。

```powershell
dotnet --version
.\windows\Build-Windows.ps1
Get-FileHash .\publish\Windows\AnbyHub.exe -Algorithm SHA256
```

如需分开还原和编译，或使用单独安装的 SDK，可使用以下方式。

```powershell
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
.\windows\Build-Windows.ps1 -DotNet $dotnet -RestoreOnly
.\windows\Build-Windows.ps1 -DotNet $dotnet -NoRestore -OutputDirectory .\publish\Windows
```

构建脚本调用 `dotnet restore` 和 `dotnet publish`，产物包含 .NET 运行时。保留整个 `publish\Windows`，包括 `e_sqlite3.dll`、默认配置、许可与第三方声明等。不要单独复制 EXE。编译输出请选择干净的暂存目录。脚本检测到输出目录内已有 `Data` 会停止，防止误把运行目录或本机数据打进发布包。

### 初次启动与升级

双击 `AnbyHub.exe` 打开控制中心。首次启动会创建本地 `Data` 和 `LocalCache`。程序从内嵌的 [profile.template.json](../windows/profile.template.json) 初始化副屏配置，已存在的设置不会随构建覆盖。更改静态默认值后要重新构建，并使用新的测试目录验证。运行中可在「副屏 → 详细设置」调整设置。仅修改随包的 `config.default.json` 不会重写已有配置。

- 升级前退出所有 Hub 实例，备份旧目录。建议先在新的暂存目录完成编译和文件核对。把必要的配置和运行组件保留在自己的电脑上。
- 不要提交或公开 `Data`、`LocalCache`、手机信任信息、令牌、额度记录、诊断文件或签名材料。`.gitignore` 仅作为辅助，公开前应单独核对文件清单。
- 公开模板将天气、观测地点、USB 信任与工作台绑定留空。Steam 游戏通过前台程序路径的 `\steamapps\common\` 识别。其他游戏请在副屏规则中把 `ExampleGame` 替换为实际进程名，用 `|` 分隔。应用不会扫描个人游戏目录。

## 2. USB 和帧率组件

这些运行组件由使用者另行准备。请从各项目官方渠道取得对应版本，并保留随附许可。程序会对下列二进制进行 SHA-256 核对。

| 功能 | 获取与放置 |
| --- | --- |
| 有线连接 | 从 [Android SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) 取得 Windows 版。此构建验证使用 37.0.3。将解压得到的 `platform-tools` 目录放入 `publish\Windows\Runtime`，确保 `Runtime\platform-tools\adb.exe` 和两个 DLL 位于同一层。保留 `NOTICE.txt`。 |
| 游戏 FPS | 从 [Intel PresentMon v2.6.0](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.0) 获取命令行程序 `PresentMon-2.6.0-x64.exe`，放入 `publish\Windows\Runtime\PresentMon`，一并保留 MIT 许可。 |

```powershell
$files = @(
    '.\publish\Windows\Runtime\platform-tools\adb.exe',
    '.\publish\Windows\Runtime\platform-tools\AdbWinApi.dll',
    '.\publish\Windows\Runtime\platform-tools\AdbWinUsbApi.dll',
    '.\publish\Windows\Runtime\PresentMon\PresentMon-2.6.0-x64.exe'
)
Get-FileHash -LiteralPath $files -Algorithm SHA256 | Format-List Path,Hash
```

| 文件 | 构建预期 SHA-256 |
| --- | --- |
| adb.exe | `BAE5CE98846B19CAA74A34900850CAA8B21D01976932B2AD83BAEB5DE5651AEE` |
| AdbWinApi.dll | `ED20ABFB8B423029A2278D3947C1A1235774AFD1B0E0E08405591E6F1D237A49` |
| AdbWinUsbApi.dll | `AC658211AC7991CE581F4F2EFFF86358ABDCA8EB1BC0F38D7686CBF4215F7C1F` |
| PresentMon-2.6.0-x64.exe | `B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF` |

Google 的默认下载可能是其他版本。遇到校验失败先核对版本、来源、架构和解压层级。开发者升级工具时，应先独立核实上游发行物，再审阅 [PanelAdb.cs](../upstream/agent/PhoneBox.Agent/PanelAdb.cs) 中完整的三个文件及 [AnbyFrameMonitor.cs](../upstream/agent/PhoneBox.Agent/AnbyFrameMonitor.cs) 的采集器路径和摘要，更新对应清单后重编译并测试连接或采帧。请勿关闭完整性检查。其他 Android 工具如果在运行不兼容的 ADB 服务，Hub 会避让，先保存正在传输的数据再处理冲突。

## 3. Android 伴侣

### 方式和输入文件

此仓库提供修改过的 WebView 页面、图标资源以及打包代码。原生实现来自 [PhoneBox v0.13.4](https://github.com/ersinkoc/phonebox/tree/v0.13.4)，脚本沿用对应官方发布 APK 中的已编译原生核心。打包过程替换前端和图标、修改标签及版本、保留上游许可，再用开发者自己的证书签名。不能仅凭这个仓库重编译上游的原生 DEX。

| 依赖 | 准备方式 |
| --- | --- |
| PhoneBox 原版 | 取得 [PhoneBox-0.13.4.apk](https://github.com/ersinkoc/phonebox/releases/download/v0.13.4/PhoneBox-0.13.4.apk)，保存为 `downloads\PhoneBox-0.13.4.apk`。SHA-256 为 `dda08826c86625eff5213d93812aa7274a159c9dd9ee50ccf976eeb94280a888` |
| Google apksig | 下载 [apksig-8.7.3.jar](https://dl.google.com/dl/android/maven2/com/android/tools/build/apksig/8.7.3/apksig-8.7.3.jar)，保存为 `downloads\apksig-8.7.3.jar`。SHA-256 为 `c070ed1394629d74641aa0906f60b2ffa1ee77e6366a1f93437f59717b1aeb89` |
| Java | JDK 17，设置 `JAVA_HOME`，确保 `bin` 下有 `java.exe`、`javac.exe`、`keytool.exe` |
| Android SDK | 安装 [SDK Build Tools](https://developer.android.com/tools/releases/build-tools) 34 与 Android Platform 34。示例用 `ANDROID_HOME` 指向 SDK。提供 `aapt2.exe` 和 `android.jar` 的实际路径 |
| Python | Python 3.10 或以上，只使用标准库。可用 `-Python` 指向解释器 |
| 自有密钥 | PKCS12 格式，私钥和密钥库使用同一个密码，存放在仓库外。默认别名 `anbyhub` |

### 首次建立签名密钥

已有可用密钥时跳过这一步，后续更新应使用同一密钥。妥善备份密钥与口令，任何一项遗失都可能使已有用户无法覆盖更新。

```powershell
$ks = Join-Path $HOME 'anbyhub-release.p12'
if (Test-Path -LiteralPath $ks) { throw '密钥文件已存在，请复用原密钥或另选路径' }
& "$env:JAVA_HOME\bin\keytool.exe" -genkeypair -storetype PKCS12 -keystore $ks -alias anbyhub -keyalg RSA -keysize 3072 -validity 10000
```

### 生成和核验 APK

```powershell
$options = @{
    UpstreamApk = '.\downloads\PhoneBox-0.13.4.apk'
    ApksigJar   = '.\downloads\apksig-8.7.3.jar'
    Aapt2       = "$env:ANDROID_HOME\build-tools\34.0.0\aapt2.exe"
    AndroidJar  = "$env:ANDROID_HOME\platforms\android-34\android.jar"
    JdkHome     = $env:JAVA_HOME
    Keystore    = (Join-Path $HOME 'anbyhub-release.p12')
    Alias       = 'anbyhub'
}
.\android-build\build.ps1 @options
```

脚本默认交互读取签名密码，自动化环境也可使用一次性注入的 `ANBY_STORE_PASSWORD` 环境变量。不要把口令写进命令行、脚本或版本控制。构建结束后清除自行设置的环境变量。

- 产物为 `publish\Android\AnbyPhonePanel.apk`，包名 `net.oxog.phonebox.deskpanel`，应用版本 `2.1.1`，版本码 `21001`。
- [BuildPanel.java](../android-build/BuildPanel.java) 验证原始 APK 摘要和签名、清单、内容、产物签名及 DEX 一致性。[icon_resources.py](../android-build/icon_resources.py) 校验资源 ID、位图和图标引用。若版本或资源不匹配，请检查原始输入，不要混用其他版本 APK。
- 不同签名不能直接覆盖相同包名的现有应用。请先备份手机设置，核对签名，再参考 [安装和迁移说明](GUIDE.md#android-app)。公开源码没有提供开发者的私钥。

## 4. 在已信任的有线手机上启用 AI 工作台

先按 [使用指南](GUIDE.md#workbench-phone) 建立普通 USB 副屏连接，确认手机已在电脑端被明确授信。只有该电脑上的指定有线手机可获得摘要。绑定脚本只操作 `Data\Hub.json` 中的 `AiUsbSerial` 字段，不能授予 USB 信任，也不会修改设备选择或忽略列表。

```powershell
$root = '.\publish\Windows'
& "$root\Runtime\platform-tools\adb.exe" devices
# 在托盘「退出全部」，再执行下面两行
$device = Read-Host '输入你已信任的有线设备序列号'
.\windows\Set-WorkbenchPhone.ps1 -Root $root -Serial $device
```

重新启动 Hub，手机通过 USB 连接后从「控制」进入 AI 工作台。如需移除 AI 绑定，在退出 Hub 后运行 `.\windows\Set-WorkbenchPhone.ps1 -Root $root -Clear`。撤销整台手机的访问权限还需在电脑端取消 USB 信任。

## 5. 验证改动

### .NET

```powershell
.\Pet\Tests\Run.ps1 -Sdk (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
dotnet run --project .\tests\workbench\LinkChecks.csproj -c Release
```

桌宠测试使用隔离存储和模拟的 CLI 工具。工作台接口测试使用模拟的 USB 与请求上下文，含约 16 秒的心跳超时验证。

### 手机前端

使用 Node.js、Playwright 与已安装的 Chrome。默认使用 Windows 常见安装位置，必要时设置 `A35_CHROME`。脚本在浏览器里模拟手机桥接、接口与事件，不要求手机在线。

```powershell
npm install --no-save --package-lock=false playwright
foreach ($name in 'ai-board','ai-reminders','companion-local','frame-meter','frames/replay-gaps','game-reconnect','notes-card','usb-exit') {
    node ".\tests\$name.cjs"
    if ($LASTEXITCODE) { throw "测试失败 $name" }
}
```

### 发行前真机核对

1. 在单独的可写目录启用桌宠，关闭副屏，确认桌宠仍能显示。反向再测一次手机独立工作。
2. 在明确授权的测试手机上核对正常连接、工作台绑定、手动返回、拔线退出和重新插线自动恢复。
3. 启动自行选择的测试游戏，确认前台自动切页和帧率采集，再从游戏菜单退出。不要把菜单表现当作游戏实战结论。
4. 分发前从干净目录打包，核对第三方许可、图像使用范围、产物哈希及签名指纹，排除开发环境和私人配置。公开项目依赖说明见 [第三方声明](../THIRD_PARTY_NOTICES.md)。

