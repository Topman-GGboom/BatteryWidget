# BatteryWidget 电量悬浮窗

[中文](#中文) | [English](#english)

---

## 中文

一个轻量的 Windows 桌面悬浮窗，用来查看无线键盘、鼠标等蓝牙设备的电量。

### 特点

- **钉在桌面层**：悬浮窗始终在所有窗口下方，不会遮挡任何软件；不出现在任务栏和 Alt+Tab 中；按 Win+D 回到桌面时依然可见
- **Win11 风格毛玻璃卡片**：圆角、半透明，可调背景不透明度和大小
- **颜色直观**：电量 ≥ 80% 绿色，21%–79% 橙色，≤ 20% 红色
- **低电量通知**：电量降到 20% 及以下时弹出 Windows 系统通知（每次只提醒一次，充电后重置）
- **自动发现设备**：设备连接或断开后，约半分钟内自动更新；断开的设备显示为灰色「未连接」
- **系统占用小**：单个 exe 约 80 KB，免安装，只依赖 Windows 自带的 .NET Framework 4.x；空闲时 CPU 接近 0%

### 下载与使用

1. 到 [Releases](../../releases) 下载 `BatteryWidget.exe`
2. 放到任意文件夹，双击运行（无需安装）
3. 程序会在系统托盘显示一个电池图标，桌面上出现悬浮窗

> 首次运行时，Windows SmartScreen 可能提示「未知发布者」，点「更多信息 → 仍要运行」即可。

### 操作

| 操作 | 效果 |
|---|---|
| 拖动悬浮窗 | 移动位置，下次启动自动恢复 |
| 鼠标悬停在设备图标上 | 显示上次刷新时间 |
| 点击设备图标 | 立即刷新，并重新开始计时 |
| 右键悬浮窗 / 托盘图标 | 菜单：立即刷新、隐藏悬浮窗、锁定位置、设置、导出诊断信息、退出 |
| 双击托盘图标 | 打开设置 |

### 设置

- 刷新间隔（1–120 分钟，默认 5 分钟）
- 开机自启动
- 低电量通知开关
- 锁定悬浮窗位置
- 背景效果（毛玻璃 / 半透明）、背景不透明度、大小（75%–200%）
- 每个设备可单独隐藏、自定义显示名称和图标（键盘 / 鼠标 / 耳机 / 手柄 / 其他）

配置保存在 exe 同目录的 `BatteryWidget.ini`；如果该目录不可写，则保存在 `%APPDATA%\BatteryWidget\`。

### 工作原理

- **电量**：读取设备节点上的电量属性 `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`，与「设置 → 蓝牙和其他设备」显示的电量来源相同
- **连接状态**：系统设备容器的连接状态 + 设备是否存在 HID 接口节点（蓝牙键鼠只有连接时才有）
- **自动更新**：监听设备变化通知，并每 30 秒对蓝牙设备做一次轻量检查
- **桌面层窗口**：窗口所有者设为桌面（Progman），并始终保持在 Z 序最底层

### 已知限制

- 只能显示 **Windows 本身能读到电量** 的设备。如果「设置 → 蓝牙和其他设备」里看不到某设备的电量，本程序也读不到
- 经典蓝牙（BT 3.0 等）模式的键鼠通常没有电量数据，建议使用 BLE（BT 5.x）模式
- 2.4G 接收器设备未充分测试；即使设备关机，只要接收器插着，也会显示为已连接
- 目前在 Windows 11 + BLE 键盘、鼠标上测试通过

### 遇到问题

右键托盘图标 →「导出诊断信息」，会生成 `诊断信息.txt`，提交 Issue 时附上即可。

### 从源码编译

无需安装 Visual Studio，双击仓库根目录的 `build.bat` 即可。它会调用 Windows 自带的 .NET Framework 编译器，在根目录生成 `BatteryWidget.exe`。

### 许可证

[MIT](LICENSE)

---

## English

A lightweight Windows desktop widget that shows the battery level of wireless keyboards, mice and other Bluetooth devices.

### Features

- **Pinned to the desktop layer**: always below every other window, never covers your apps; hidden from the taskbar and Alt+Tab; stays visible after Win+D
- **Windows 11 style frosted-glass card**: rounded corners, translucent, adjustable background opacity and size
- **Color-coded levels**: ≥ 80% green, 21%–79% orange, ≤ 20% red
- **Low-battery notification**: a Windows notification when a device drops to 20% or below (once per drop, reset after charging)
- **Automatic discovery**: connected or disconnected devices update within about 30 seconds; disconnected devices are shown greyed out as "未连接" (disconnected)
- **Tiny footprint**: a single ~80 KB exe, no installation, depends only on the .NET Framework 4.x built into Windows; near 0% CPU when idle

### Download & usage

1. Download `BatteryWidget.exe` from [Releases](../../releases)
2. Put it in any folder and double-click to run (no installation)
3. A battery icon appears in the system tray and the widget appears on the desktop

> On first launch Windows SmartScreen may warn about an "unknown publisher". Click "More info → Run anyway".

### Controls

| Action | Result |
|---|---|
| Drag the widget | Move it; the position is remembered |
| Hover over a device icon | Show the last refresh time |
| Click a device icon | Refresh now and restart the refresh timer |
| Right-click the widget / tray icon | Menu: refresh, hide widget, lock position, settings, export diagnostics, exit |
| Double-click the tray icon | Open settings |

### Settings

- Refresh interval (1–120 minutes, default 5)
- Start with Windows
- Low-battery notification on/off
- Lock widget position
- Background effect (frosted glass / translucent), background opacity, size (75%–200%)
- Per device: hide, custom display name and icon (keyboard / mouse / headset / gamepad / other)

Settings are stored in `BatteryWidget.ini` next to the exe, or in `%APPDATA%\BatteryWidget\` if that folder is not writable.

### How it works

- **Battery level**: reads the device property `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`, the same source used by *Settings → Bluetooth & devices*
- **Connection state**: the system device-container connection state, plus whether the device has HID interface nodes (Bluetooth keyboards and mice only have them while connected)
- **Auto refresh**: listens for device-change notifications and runs a lightweight Bluetooth check every 30 seconds
- **Desktop-layer window**: the window is owned by the desktop (Progman) and is always kept at the bottom of the Z-order

### Known limitations

- Only devices whose battery level **Windows itself can read** are shown. If *Settings → Bluetooth & devices* doesn't show a battery level for a device, this app can't read it either
- Keyboards and mice in classic Bluetooth (BT 3.0, etc.) mode usually expose no battery data; use BLE (BT 5.x) mode instead
- 2.4 GHz receiver devices are not well tested; they are shown as connected as long as the receiver is plugged in, even if the device is off
- Tested on Windows 11 with BLE keyboards and mice

### Troubleshooting

Right-click the tray icon → "导出诊断信息" (Export diagnostics). It creates `诊断信息.txt`; please attach it when opening an issue.

### Build from source

No Visual Studio needed: double-click `build.bat` in the repository root. It uses the .NET Framework compiler built into Windows and produces `BatteryWidget.exe` in the root folder.

### License

[MIT](LICENSE)
