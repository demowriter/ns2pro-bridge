<div align="center">

<img src="docs/images/icon.png" width="76" alt="NS2 Pro Bridge Icon" />

# NS2 Pro Bridge

**Windows 11 上的 Nintendo Switch 2 Pro 手柄桥接工具**  
支持 **USB 有线** 与 **低功耗蓝牙（BLE）** 接入，一键切换 **原生 NS2 Pro / Xbox 360 / 初代 Switch Pro** 三种虚拟手柄输出，内置转译游戏与《空洞骑士：丝之歌》专用适配。

<p>
  <img src="https://img.shields.io/badge/Version-v1.0-2563EB?style=flat-square" alt="Version v1.0" />
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20x64-1B2A41?style=flat-square" alt="Windows 11 x64" />
  <img src="https://img.shields.io/badge/Input-USB%20~250Hz%20%7C%20BLE%20~130Hz-0EA5E9?style=flat-square" alt="Input Rate" />
  <img src="https://img.shields.io/badge/Stack-.NET%208%20WPF%20%2B%20Go%201.26-475569?style=flat-square" alt="Tech Stack" />
  <img src="https://img.shields.io/badge/Virtual%20USB-GPL--3.0-EF6B51?style=flat-square" alt="GPL-3.0" />
</p>

<p>
  <a href="#快速开始">快速开始</a> ·
  <a href="#核心特性">核心特性</a> ·
  <a href="#输出模式对比">输出模式</a> ·
  <a href="#游戏适配指南">游戏适配</a> ·
  <a href="#系统要求与第三方依赖">依赖与下载</a> ·
  <a href="#从源码构建">源码构建</a> ·
  <a href="#致谢与许可">致谢与许可</a>
</p>

<br />

<img src="docs/images/preview-native-ble.png" width="820" alt="NS2 Pro 手柄助手主界面（原生 NS2 Pro · 蓝牙已连接）" />

</div>

---

## 快速开始

> [!IMPORTANT]
> 本仓库**未附带** USB/IP 驱动安装包。首次使用前，请先下载并安装 **[usbip-win2 0.9.8.1](https://github.com/vadimgrn/usbip-win2/releases/download/v.0.9.8.1/USBip-0.9.8.1-x64.exe)**（校验信息见[系统要求与第三方依赖](#系统要求与第三方依赖)）。若系统已安装该驱动，可跳过此步。

### 1. 获取并运行
- 前往 [Releases](https://github.com/demowriter/ns2pro-bridge/releases) 下载对应版本的压缩包（提供 **轻量便携版** 与 **免装 .NET 的独立自包含版**），解压后双击 `NS2Pro.exe`；或按[从源码构建](#从源码构建)自行编译。
- 双击打开 `NS2Pro.exe`。助手启动后会自动搜索手柄，默认 **USB 优先**。
- 支持常驻系统托盘与明暗磨砂切换：点击顶栏太阳 / 月亮图标（或右键托盘菜单）可实时切换 **深色 / 浅色 Windows 11 原生 Acrylic 磨砂主题**；点击右上角关闭按钮或底部 **「收至托盘」** 会保持手柄连接在后台运行；单击托盘图标可恢复窗口，右键托盘可快速切换输出模式或 **「断开并退出」**（退出时自动移除虚拟手柄）。再次启动同一程序也可唤回窗口。

### 2. 连接手柄

#### USB 有线连接（推荐用于高稳定性场景）
1. **先打开助手**，使用支持数据传输的 USB 线连接 Switch 2 Pro 手柄。
2. 等待界面显示 **「有线已连接」** 后再启动游戏。
3. 若提示控制接口被占用，请先退出正在占用手柄的游戏或第三方手柄工具后重试。
4. Windows 设备管理器中可能同时出现实体手柄与虚拟手柄。助手会保留实体手柄的 WinUSB 控制接口，以完整数据报告读取按键。

#### 低功耗蓝牙连接（免配对）
1. 打开电脑蓝牙并拔掉手柄数据线。
2. 长按手柄 USB-C 接口旁的 **SYNC** 小圆键，直到指示灯开始滚动。
3. 直接等待助手显示 **「蓝牙已连接」**。
4. **请勿**在 Windows 蓝牙设置中手动添加设备（即使系统列表中出现「未知设备」也不要点击）。助手会自动尝试读取已知地址，不向手柄写入配对密钥。
5. 手柄休眠后若未自动恢复连接，重新长按 **SYNC** 即可。

### 3. 选择输出模式并开始游玩
- 游戏可直接识别时，保持默认的 **原生 NS2 Pro** 模式。
- 仅支持 XInput 的游戏切换至 **Xbox 360**；支持初代 Pro 的游戏可切换至 **NS Pro 一代**。
- 切换有线 / 蓝牙或切换输出模式时会短暂重建虚拟设备；不支持热插拔的游戏需重新启动。
- 优先让游戏直接识别虚拟手柄；仍无法识别时，再点击顶部 **「游戏适配」** 标签使用专用适配。

---

## 核心特性

* **USB 有线高回报率（~250 Hz）：** 接管实体手柄 WinUSB 控制接口读取完整输入报告，本机实测约 250 Hz，适合需要稳定低延迟操作的动作或平台游戏。
* **低功耗蓝牙免配对直连（~130 Hz）：** 基于 GATT 自动发现与地址缓存直连，无需在 Windows 系统设置中配对，近距离良好信号下实测约 130 Hz。
* **蓝牙低延迟调度与自动维持：** 活动蓝牙会话期间自动为助手与虚拟输出组件申请 Windows 高性能调度；每秒检测连接参数，持续变慢时最多自动重新请求两次 `7.5 ms` 连接间隔与零外设延迟。断开后恢复默认调度，不改动系统电源计划、蓝牙驱动或注册表。
* **事件驱动零阻塞转发：** 原生虚拟手柄以实体输入为时钟，不再等待固定 `4 ms` 输出周期；收到报告即唤醒专用发送线程，不阻塞蓝牙回调。连续模拟量可合并为最新状态，按键按下与释放严格保序。
* **三模式虚拟手柄输出：** 内置 **原生 NS2 Pro**、**Xbox 360** 与 **NS Pro 一代** 三种虚拟设备，连接方式与输出模式独立保存，启动时自动恢复上次模式。
* **GL / GR 背键自定义映射：** 原生模式下独立保留 GL / GR；兼容模式下默认映射为左右摇杆按下（LS / RS）。支持自定义映射为 A / B / X / Y、肩键、扳机、摇杆按下等，跨连接方式与输出模式保留并自动保存；「恢复默认」仅还原两个背键。
* **HD 震动与双马达反馈转换：** 支持约 `0.4 s` 的一键「测试震动」及全局强度调节（同步作用于游戏反馈）；可将 Xbox 360 双马达反馈与初代 Switch Pro 震动转换为手柄震动。
* **3D 六轴体感可视化与一键静置校准：** 内置四元数与重力融合的实时 3D 立体手柄姿态仪（带三轴空间坐标、俯仰 / 翻滚 / 偏航角与角速度实时条），未连接时支持鼠标拖拽预览，平放手柄即可校准并保存零偏。
* **Windows 11 原生 Acrylic 磨砂与明暗双主题：** 通过 DWM 原生 Acrylic 实时背景虚化与圆角窗口呈现半透明磨砂控制台，支持顶部一键或托盘菜单随时热切深色 / 浅色主题并自动记忆。
* **内置游戏适配列表：** 提供转译游戏的 SDL3 一键适配 / 还原与原生参数启动，以及《空洞骑士：丝之歌》的 BepInEx 5 + InControl 手柄插件一键安装。

---

## 输出模式对比

| 输出模式 | 虚拟设备 ID | 适用游戏 | 按键布局 | 六轴体感 | 震动反馈 | 默认背键（GL / GR） |
| :--- | :---: | :--- | :--- | :---: | :---: | :--- |
| **原生 NS2 Pro**（默认） | `057E:2069` | 原生支持 Switch 2 Pro 或 SDL3 的游戏 | 原生任天堂布局 | 完整透传 | HD 震动 | 独立原生背键 |
| **Xbox 360** | `045E:028E` | 支持 XInput 的 PC 游戏 | 按位置对应（实体 B/A/Y/X → Xbox A/B/X/Y；ZL/ZR → LT/RT 满量程） | 仅助手内预览 | 双马达转换 | 左 / 右摇杆按下 |
| **NS Pro 一代** | `057E:2009` | 支持初代 Switch Pro 的游戏 | 原生任天堂布局 | 完整转换 | 震动转换 | 左 / 右摇杆按下 |

<table>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/preview-native-light.png" alt="浅色磨砂主题预览" /><br />
      <sub><b>浅色磨砂主题 · Windows 11 Acrylic 半透明</b></sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/preview-xbox-usb.png" alt="Xbox 360 有线模式预览" /><br />
      <sub><b>Xbox 360 兼容模式 · USB 有线 250 Hz</b></sub>
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <img src="docs/images/preview-adapters.png" alt="游戏适配深色模式预览" /><br />
      <sub><b>游戏适配中心（深色磨砂）</b></sub>
    </td>
    <td align="center" width="50%">
      <img src="docs/images/preview-adapters-light.png" alt="游戏适配浅色模式预览" /><br />
      <sub><b>游戏适配中心（浅色磨砂）</b></sub>
    </td>
  </tr>
</table>

---

## 游戏适配指南

点击顶部导航栏 **「游戏适配」** 即可管理以下两类专用适配。

### 转译游戏（Recompiled Games）

1. **添加游戏：** 点击 **「+ 添加游戏」**，选中游戏的 64 位主程序（`.exe`）。请避开安装包、解压器、启动器与 `*_xlate.exe`。助手会自动检查该目录及同名子目录、`runtime`、`bin` 和 SDL3 所在位置，并将路径保存到本机配置中；点击「刷新」可重新扫描。
2. **一键适配 SDL3：** 仅对包含独立 x64 `SDL3.dll` 的游戏提供。助手会校验 `Adapters\Recompiled\SDL3` 下的运行库，保留已有按键配置，补齐缺少的 `libusb-1.0.dll` 与 `gamecontrollerdb.txt`，必要时替换 `SDL3.dll` 并将原件备份为 `SDL3.dll.ns2pro-original`。
3. **原生启动：** 点击 **「原生启动」** 后，助手会自动切回原生 NS2 Pro，等待虚拟输出就绪并发送可选唤醒指令，再以游戏目录为工作目录直接启动所选程序（不依赖批处理或 Python）。所需环境变量仅作用于该游戏进程及其子进程，直接双击游戏原 EXE 不会自动带入这些参数。
4. **内置输入库游戏：** 没有独立 `SDL3.dll` 的游戏点击 **「尝试原生」** 时仅传递启动参数，不替换任何游戏文件。若内置输入库无法识别 NS2 Pro，可先在主界面切换为 **Xbox 360** 或 **NS Pro 一代**，再点击 **「按当前模式启动」**。
5. **一键还原：** 若替换后出现异常，关闭游戏并点击 **「还原 SDL3」**。该操作只会恢复助手生成的原件备份，不会删除其他支持文件或改动游戏存档。

> [!NOTE]
> 列表显示「已适配」表示运行库已就位；实际按键、震动和体感效果仍取决于游戏自身支持及游戏内输入设置。

---

### 《空洞骑士：丝之歌》（Hollow Knight: Silksong）

1. **选择游戏目录：** 在卡片右上角点击 **「选择游戏目录」**，选中包含 `Hollow Knight Silksong.exe` 的文件夹（游戏移位后重新选择即可）。
2. **一键添加支持：** 先退出游戏，点击 **「一键添加支持」**。
   - 干净的 x64 Mono 目录会自动使用仓库内置包补装 **BepInEx 5.4.23.6**；若已有兼容的 BepInEx 5 会直接复用。
   - 默认同时安装 **`NS2ProSilksong`** 手柄插件与 **`SilksongAssist 1.0.0`** 辅助 Mod（游戏内按 `F1` 呼出，可独立运行）。取消勾选「同时安装 SilksongAssist」仅影响本次及后续安装，不会删除已安装的 Mod。
   - 重复安装相同文件仅做校验；如遇文件冲突会保留原文件并提示，不会修改游戏主程序、原有插件或存档。
3. **安装路径：**
   ```text
   <游戏目录>\BepInEx\plugins\NS2ProSilksong\NS2ProSilksong.dll
   <游戏目录>\BepInEx\plugins\SilksongAssist\SilksongAssist.dll
   ```
4. **运行与验证：**
   - 保持助手运行并处于 **原生 NS2 Pro** 模式（切至 Xbox 360 或 NS Pro 一代时，助手会暂停向手柄插件发送输入以避免重复操作）。
   - 插件通过同一 Windows 会话内的共享内存读取助手映射后的输入，直接注册至游戏 InControl 并调用原版 Nintendo Switch 按键样式（B 为下方按钮、A 为右边按钮，确认/取消跟随游戏设置，支持震动回传，不额外添加体感玩法）。
   - 游戏就绪后，助手底栏将显示 **「《丝之歌》已接入」**，按任意手柄按键即可切换输入来源。若未接入，重启游戏并检查 `BepInEx\LogOutput.log` 是否出现 `NS2 Pro adapter ready` 与 `NS2 Pro attached`。
5. **移除适配：** 退出游戏，删除上述 `NS2ProSilksong.dll`（或单独删除 `SilksongAssist.dll`）即可，保留现有 BepInEx 与其他插件。

---

## 校准与蓝牙调优指南

### 六轴体感静置校准
1. 将 Switch 2 Pro 手柄平放在稳固桌面上，**校准期间不要触碰或移动手柄**。
2. 点击主界面右侧 **「静置校准」**，保持静止约 **2 秒**。
3. 校准完成后零偏会自动写入本机配置，后续无需重复校准。

### 蓝牙输入频率偏低、滞后或断连排查
- **改善无线环境：** 尽量将手柄置于蓝牙接收天线附近；台式机请确认主板背部的 Wi-Fi / 蓝牙天线已拧紧，避免金属机箱遮挡。
- **读懂状态栏指标：** 左下角 Hz 表示最近 1 秒实体手柄送入助手的有效报告数（与游戏帧率无关）。信号值取自连接前广播；缓存地址直连时改为显示平均输入间隔（不等于游戏端到端总延迟）。
- **优先有线：** `7.5 ms` 连接间隔为协商请求值，不保证弱信号下持续满速；追求极致稳定请直接插线。

<details>
<summary><b>展开查看蓝牙实测数据与日志指标说明</b></summary>

- **弱信号实测：** 信号较弱时，连续三个 5 秒窗口输入率为 `56.3 Hz`、`60.4 Hz`、`66.7 Hz`，期间最长收包间隔达到 `105–180 ms`；更弱信号下可能触发断连。
- **良好蓝牙转发实测：** 一次近距离实测中，虚拟 HID 读取到 `815` 个不同时间戳（约 `130.3 Hz`），从助手进入蓝牙回调到虚拟 HID 读取报告平均耗时约 **`0.24 ms`**（不含无线等待、游戏处理与显示延迟）。
- **输入频率参数说明：** 手柄输入描述符中相关字段含义尚未完全确认；短测写入 `250` 时实际未能达到 `200 Hz`，因此常规蓝牙启动维持已验证稳定的 `133` 参数。
- **日志字段含义：**
  - `Windows 回调`：系统时间戳到达助手回调的估计耗时。
  - `收包至管道`：进入助手到交给虚拟设备组件的处理耗时。
  - `界面取帧`：仅反映 WPF 窗口绘制频率，与游戏输入转发无关。

</details>

---

## 已知限制

* **单只手柄：** 当前版本仅接收并转发一只实体 Switch 2 Pro 手柄。
* **无音频与 NFC：** 未模拟手柄耳机、麦克风以及 NFC / amiibo 功能。
* **无键鼠映射：** 助手专注虚拟手柄透传与适配，不提供键盘或鼠标模拟。
* **兼容模式按键差异：** Xbox 360 模式下体感仅在助手内预览，C 键与截图键无独立 XInput 功能；NS Pro 一代模式下 C 键无独立输出。
* **热插拔依赖游戏支持：** 切换连接方式或输出模式会重建虚拟设备，部分游戏需要重启才能重新识别。

---

## 系统要求与第三方依赖

### 运行与构建必需（需自行安装）

| 组件 | 版本 | 用途 | 获取方式 / 下载链接 | 校验与说明 |
| :--- | :--- | :--- | :--- | :--- |
| **Windows 11** | x64 | 运行平台 | — | 支持 BLE 吞吐优化与自定义连接参数 |
| **usbip-win2** | `0.9.8.1` | 虚拟 USB 驱动（**必须**） | [直接下载 `USBip-0.9.8.1-x64.exe`](https://github.com/vadimgrn/usbip-win2/releases/download/v.0.9.8.1/USBip-0.9.8.1-x64.exe)<br />[官方发布页](https://github.com/vadimgrn/usbip-win2/releases/tag/v.0.9.8.1) | **本仓库未附带安装包**<br />SHA256: `38cad6d4432b52d5bb9409d9ad03b72fdffc4ada4cd3a48fbeca1a2752a8518a`<br />许可：[USBIP-LICENSE.txt](licenses/USBIP-LICENSE.txt) |
| **.NET 8 SDK** | `8.x` | 源码构建桌面端与检查程序 | [官方下载页](https://dotnet.microsoft.com/download/dotnet/8.0) | 仅从源码编译时需要 |
| **Go** | `1.26.2` | 源码构建 `src/native` | [下载 `go1.26.2.windows-amd64.msi`](https://go.dev/dl/go1.26.2.windows-amd64.msi)<br />[全部版本](https://go.dev/dl/) | 版本与 [src/native/go.mod](src/native/go.mod) 一致 |

> [!NOTE]
> `usbip-win2` 为系统级驱动，退出或删除本程序不会自动卸载它。如其他软件也依赖 USB/IP 请保留；如需卸载，请通过 Windows **「已安装的应用」** 卸载（过程中 USB 设备可能短暂重连）。

### 仓库内置第三方运行库（供校验与溯源）

| 组件 | 仓库路径 | 官方下载 / 上游地址 | SHA256 | 许可 |
| :--- | :--- | :--- | :--- | :--- |
| **BepInEx 5.4.23.6**（Windows x64） | `Adapters/Silksong/Dependencies/BepInEx_win_x64_5.4.23.6.zip` | [直接下载 ZIP](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip)<br />[官方发布页](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) | `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755` | [BepInEx-LICENSE.txt](licenses/BepInEx-LICENSE.txt) |
| **SDL3**（Switch 2 适配构建） | `Adapters/Recompiled/SDL3/SDL3.dll` | [libsdl-org/SDL](https://github.com/libsdl-org/SDL) | `832CF4CDD7D4339B8EA82088998C6C4355305D0058E9CDF01AD3AC870334D0C7` | [SDL3-LICENSE.txt](licenses/SDL3-LICENSE.txt) |
| **libusb 1.0.29** | `Adapters/Recompiled/SDL3/libusb-1.0.dll` | [官方源码包](https://github.com/libusb/libusb/releases/download/v1.0.29/libusb-1.0.29.tar.bz2)<br />[v1.0.29 发布页](https://github.com/libusb/libusb/releases/tag/v1.0.29) | `5072054CB3002AE071F382AD5C2C2B0092D9451C537D0C13444C2B6F968F7251` | [libusb-COPYING.txt](licenses/libusb-COPYING.txt) |
| **gamecontrollerdb** | `Adapters/Recompiled/SDL3/gamecontrollerdb.txt` | 随上述 SDL3 适配包配套使用 | `D9C8DE40EB8FF6A561F0860E43867BCC57C216181B128112E7AAA552F6156048` | — |

> 说明：仓库中的 `SDL3.dll` 为支持 Switch 2 的专用构建，不等同于 SDL 通用发行版中的同名文件；BepInEx 压缩包内的 Doorstop、Harmony 等组件保留各自原许可。

---

## 从源码构建

先关闭正在运行的 `NS2Pro` 和 `NS2Pro.USB`，在仓库根目录打开 PowerShell：

```powershell
# 标准构建：运行检查、编译原生 USB 组件并发布桌面程序
.\Build.ps1
```

如需同时重建《空洞骑士：丝之歌》的两个插件及校验文件（需要本机游戏自带的托管程序集与 BepInEx 5；编译不会改动游戏目录）：

```powershell
.\Build.ps1 -WithSilksong -Game "D:\Games\Hollow Knight Silksong"
```

构建完成后，根目录将生成 `NS2Pro.exe`，`runtime\NS2Pro.USB.exe` 会由助手按相对路径自动拉起。日常使用只需运行 `NS2Pro.exe`。

### 目录结构与本机数据

| 路径 | 说明 | 是否纳入版本库 |
| :--- | :--- | :---: |
| `src/` | WPF 桌面界面、有线/蓝牙连接、低延迟调度、背键映射与游戏列表 | 是 |
| `src/native/` | Go 虚拟 USB 设备服务（事件驱动 NS2 Pro、Xbox 360、NS Pro 一代） | 是 |
| `checks/` | 协议、映射、震动与打包逻辑自检工具（`Build.ps1` 会先执行） | 是 |
| `Adapters/` | 转译游戏 SDL3 适配资源、《丝之歌》插件及 SilksongAssist 源码与依赖 | 是 |
| `licenses/` | 全部第三方组件许可证、上游来源与哈希记录 | 是 |
| `runtime/NS2Pro.USB.exe` | 构建生成的原生虚拟 USB 组件，需保持与 `NS2Pro.exe` 的相对位置 | 否 |
| `data/` | 本机配置（`settings.json`）、缓存蓝牙地址（`last.txt`）与轮换日志（`NS2Pro.log`） | 否 |
| `driver/` | 本机自行备份的 `USBip-0.9.8.1-x64.exe`（可选） | 否 |

> [!TIP]
> 删掉 `data\last.txt` 可强制重新扫描蓝牙地址。对外分享 `data\NS2Pro.log` 前，请先检查并清理其中的本机路径与设备信息。

---

## 致谢与许可

本程序独立开发，与 Nintendo、Microsoft 无隶属或背书关系。详细组件清单、版本提交号及校验值见 **[licenses/来源.txt](licenses/来源.txt)**。

* **[Alia5/VIIPER](https://github.com/Alia5/VIIPER)：** `src/native` 虚拟 USB 组件基于 VIIPER 修改，保留 **GPL-3.0** 许可（见 [src/native/LICENSE.txt](src/native/LICENSE.txt)）。
* **[LeonChrome/XinHeLianSheng-Pro2-Bridge](https://github.com/LeonChrome/XinHeLianSheng-Pro2-Bridge)：** `src/Feedback.cs` 中的初代 Switch 震动转换与 `src/Win11CustomConnectionParameters.cs` 取自并修改自该项目，保留 **Apache-2.0** 许可（见 [licenses/PRO2-Apache-2.0.txt](licenses/PRO2-Apache-2.0.txt) 与 [licenses/PRO2-NOTICE.md](licenses/PRO2-NOTICE.md)）。
* **[vadimgrn/usbip-win2](https://github.com/vadimgrn/usbip-win2)：** Windows 签名内核态 USB/IP 驱动。
* **[BepInEx/BepInEx](https://github.com/BepInEx/BepInEx)、[libsdl-org/SDL](https://github.com/libsdl-org/SDL)、[libusb/libusb](https://github.com/libusb/libusb)：** 游戏适配所需的加载框架与底层库，各自保留原许可。
* **[ndeadly/switch2_controller_research](https://github.com/ndeadly/switch2_controller_research)、[TommyWabg/Switch2Connect](https://github.com/TommyWabg/Switch2Connect)、[tonytgrt/joycon2cpp](https://github.com/tonytgrt/joycon2cpp)、[SquareDonut1/SPro2Win](https://github.com/SquareDonut1/SPro2Win)：** 蓝牙 GATT 初始化、协议解析与键位映射参考。
