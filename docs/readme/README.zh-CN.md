<h1 align="center">Pi Sense</h1>

<p align="center">
  <a href="https://github.com/kaito-kw-lee/pi_sense/releases/latest"><img src="https://img.shields.io/badge/release-v0.1.0-blue" alt="Release v0.1.0"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20x64-0078D6" alt="Windows x64">
  <a href="../../LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT License"></a>
</p>

<p align="center"><a href="../../README.md">English</a> · <a href="README.ko.md">한국어</a> · <strong>简体中文</strong> · <a href="README.ja.md">日本語</a></p>

<p align="center">
  <strong>用 USB 键盘和鼠标玩 Android 游戏。</strong><br>
  Raspberry Pi 将按键和鼠标移动转换为蓝牙手柄输入。
</p>

<p align="center">
  <kbd>Raspberry Pi 4B</kbd>  <kbd>Bluetooth Classic HID</kbd>  <kbd>Android</kbd>  <kbd>Windows · .NET 8</kbd>
</p>

<p align="center">
  <a href="#快速开始">快速开始</a> ·
  <a href="#默认按键">默认按键</a> ·
  <a href="#常用命令">常用命令</a> ·
  <a href="#故障排查">故障排查</a>
</p>

![Raspberry Pi 将键鼠输入作为手柄信号发送到 Android 手机](../images/hero.png)

**用 WASD 移动，用鼠标转动视角。** 请选择支持手柄的 Android 游戏或测试应用。请先[在 Pi 上安装 Pi Sense](#快速开始)。

- **[按键映射](#6-更改按键映射)** 可将多个键分配给同一动作，也可使用鼠标侧键。
- **[视角控制](#7-调整摇杆与灵敏度)** 可分别调整水平和垂直灵敏度，并设置摇杆回中时间。
- **[游戏预设](#5-游戏预设)** 将映射和灵敏度保存在电脑上。切换游戏时选择预设并点击 **写入 Pi**。

## 工作原理

**虚线**表示配置传输路径，**实线**表示游戏输入路径。

![Windows 将配置写入 Pi，Pi 将 USB 输入转换为 Android 蓝牙手柄信号](../images/en/architecture.svg)

| 步骤 | 操作 | 说明 |
| --- | --- | --- |
| 1 | 编辑 | 在 Windows 应用中设置按键和灵敏度。 |
| 2 | 发送 | **写入 Pi** 通过局域网中的 HTTPS 连接发送配置。 |
| 3 | 应用 | Pi Sense 服务保存并应用配置。 |
| 4 | 转换 | 默认情况下，按下 Pi 键盘的 **Space** 生成 **A** 信号。 |
| 5 | 传输 | Pi 通过 Bluetooth Classic HID 将信号发送到配对手机。 |
| 6 | 游戏 | 支持手柄的 Android 游戏收到 **A** 按键。 |

> [!TIP]
> **使用默认设置可跳过步骤 1–3。** 写入后即可关闭电脑。Pi 每次启动都会加载已保存的配置。

## 硬件与连接

![Pi 4B 的 USB 接口、电源、手机和可选电脑连接](../images/en/hardware-setup.svg)

| 设备 | 连接方式 |
| --- | --- |
| [Raspberry Pi 4 Model B](https://www.raspberrypi.com/products/raspberry-pi-4-model-b/) | 使用 64 位 Raspberry Pi OS Lite，开启 SSH 并连接互联网。 |
| 键盘和鼠标 | 将有线设备或 2.4 GHz 接收器插入黑色 USB 2.0 接口。不支持仅通过蓝牙连接的输入设备。 |
| 电源 | 连接 USB-C 电源，等待 Pi 启动。 |
| Android 手机 | 开启蓝牙并打开手柄测试应用。 |
| Windows 电脑（可选） | 仅在配置时需要与 Pi 连接到同一可信网络。 |

> [!WARNING]
> **请先确认 SSH 可用。** 安装时会重启蓝牙，可能中断已有连接。Pi Sense 运行时会独占所选键盘和鼠标。

## 快速开始

### 1. 在 Pi 上安装

在电脑终端中，将 `user` 和 `raspberrypi.local` 换成用户名和 Pi 的主机名或 IP 地址。

```sh
ssh user@raspberrypi.local
```

在 **Pi 的 SSH 终端**运行以下命令。已安装 Git 时可跳过前两行。

```sh
sudo apt update
sudo apt install -y git
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
bash scripts/check.sh
sudo bash scripts/install.sh
sudo pi-sense status
```

确认服务为 `active (running)` 且日志显示 `SDP registered`。首次配对前 `bonded=False` 属正常现象。

### 2. 测试输入

```sh
sudo pi-sense status
```

确认 `connected` 为 `true`，且 `channels` 有两个通道。

### 3. 连接 Windows 应用

默认语言为英语。在首屏 **Connection & Status** 顶部的 **Language** 中选择 **简体中文**，立即生效，无需连接 Pi。电脑会记住此选择。截图使用英文界面。

1. 在[最新版本](https://github.com/kaito-kw-lee/pi_sense/releases/latest)的 **Assets** 中下载以 `win-x64.zip` 结尾的文件。完整解压后，运行 `PiSense` 文件夹中的 `PiSense.exe`。无需另行安装 .NET。

2. 查看安装结束时显示的 **电脑注册码** 和证书指纹。注册码仅可用一次，5 分钟后过期。需要新码时在 **Pi** 上运行以下命令。

   ```sh
   sudo pi-sense enroll
   ```

3. 在 **连接与状态** 输入 Pi 主机名或 IPv4 地址和注册码，点击 **连接**。仅在证书指纹与 Pi 终端完全一致时批准。

![语言、主机名和一次性注册码](../images/en/connection.png)

下次使用相同主机名并留空注册码。注册新电脑会撤销旧电脑的授权。手机配对码与电脑注册码不同。

### 4. 选择输入设备

只有一套键鼠时保留 **自动选择**。多台设备请在 **输入设备** 中分别指定。同型号设备重新连接时请使用原 USB 接口。

<details>
<summary>查看设备选择界面</summary>

![键鼠选择和 USB 设备列表](../images/en/devices.png)

</details>

### 5. 游戏预设

在 **按键映射 → 游戏预设** 选择 **绝区零**。这会加载映射、灵敏度、摇杆、扳机、报告间隔和回中时间，并保留键鼠设备选择。

![已选择绝区零预设](../images/en/mapping.png)

| 绝区零操作 | 键盘和鼠标 | 输出 |
|---|---|---|
| 移动 / 视角 | WASD / 移动鼠标 | 左 / 右摇杆 |
| 普通攻击 / 闪避 | 左键 / 右键或左 Shift | X / A |
| 特殊技 / 终结技 / 角色特殊能力 | E / Q / R | Y / RT / B |
| 下一位 / 上一位角色 | Space / C 或两个鼠标侧键 | RB / LB |
| 锁定 / 交互 | 中键 / F | RS / A |

实际操作取决于游戏内设置。F 和闪避均发送 A，由游戏根据场景决定动作。

- **保存** 覆盖当前预设，包括内置预设。**撤销更改** 重新加载上次保存的设置。
- 修改内置预设后显示 **已自定义**。确认 **管理 → 恢复默认值** 会删除保存的修改和当前编辑。
- **另存为新预设** 用当前编辑创建预设。**管理** 可复制已保存的预设，或重命名、删除自己的预设。
- 预设保存在 `%LOCALAPPDATA%\PiSense\Presets`。**写入 Pi** 只应用当前配置。要在电脑保留修改，请另行保存预设。
- **配置文件 → 加载默认值** 恢复 FPS 设置。[完整配置文件](#8-保存与应用配置)也包含设备选择。

### 6. 更改按键映射

以 FPS 配置为例，按以下步骤为 A 增加 Space 以外的按键。

1. 点击手柄图中的 **A** 或在输出列表选择 **A**。
2. 在 **输入布局** 选择灰色按键，或点击 **检测** 后按下 **Pi 上的键盘**按键。
3. 点击 **分配**。按键变绿，悬停可查看动作。
4. 点击绿色 **Space** 并选 **删除** 可移除映射。选择 **更改** 可重新分配。
5. 点击 **写入 Pi**。

重新分配会替换旧映射。多个键可对应同一按钮。

### 7. 调整摇杆与灵敏度

![右摇杆、径向跳过、轴灵敏度和时间设置](../images/en/sensitivity.png)

| 设置 | 初始值 | 调整方法 |
| --- | --- | --- |
| 鼠标移动 | 右摇杆 | 选择控制视角的摇杆。 |
| X / Y 轴灵敏度 | 3.00 / 3.00 | 视角过快时降低对应轴灵敏度。 |
| 死区 | 径向跳过，20 | 微小移动无响应时逐步调整。 |
| 首次移动即应用灵敏度 | 开 | 死区补偿时，每次报告的第一个计数也应用灵敏度。 |
| 报告间隔 | 4 ms | 尝试 2 ms 时检查丢失周期和卡顿。 |
| 回中方式 | 立即回中 | 首次无输入时清除鼠标输出，超出最大倾斜度的移动不累积。 |
| 回中时间 | 定时为 8 ms | 需大于报告间隔。125 Hz 鼠标卡顿时试用 **定时回中** 和 10 ms。 |

**升级时**请同时更新 Pi 服务和应用。旧配置和预设保留原行为。开启 **首次移动即应用灵敏度**，选择 **立即回中** 后 **写入 Pi**。电脑预设需另行保存。

**视角仍慢？** 将一个键映射到 `RS_RIGHT`，倾斜度设为 128。比较按住该键和快速右移鼠标的速度。若都慢，请提高游戏内手柄灵敏度。达到最大倾斜后，提高 Pi 灵敏度无法继续加速。

### 8. 保存与应用配置

![配置文件、恢复和写入 Pi 按钮](../images/en/profile.png)

- **另存为** 保存到电脑，**打开文件** 加载其他游戏的设置。
- **写入 Pi** 应用设置。确认保存成功且版本增加后可关闭电脑。更改映射或灵敏度无需重新配对。
- 写入中断时重连并 **从 Pi 读取** 以核实版本。选择 **恢复上一版本** 可回退。

## 默认按键

![默认摇杆、正面按钮和鼠标映射](../images/en/key-mapping.svg)

| 键盘和鼠标 | 手柄 |
| --- | --- |
| W / A / S / D | 左摇杆上 / 左 / 下 / 右 |
| 移动鼠标或 I / J / K / L | 右摇杆 |
| 方向键 | 十字键 |
| Space / C / R / E | A / B / X / Y |
| 左键 / 右键 | RT / LT |
| 鼠标侧键 `BTN_SIDE` / `BTN_EXTRA` | RB / LB |
| 左 Shift / 中键 | LS / RS |
| Esc / F2 | Start / Select |
| Tab / F1 / M | Extra 1 / Home / Extra 2 |

基于[默认 FPS 配置](../../pi/default.json)。特殊按钮支持因手机和游戏而异。

## 更新现有安装

更新 Windows 应用，在 Pi 的最新源码目录运行 `sudo bash scripts/install.sh --update`。蓝牙将重启。Pi Sense 仅使用 Generic HID，保留原有配置、预设、电脑认证信息和手机配对记录。仅支持指定手柄的游戏可能无法识别输入。

如果 Android 仍显示旧名称或按键异常，请在 Android 上取消旧设备的配对。在 Pi 上运行 `sudo pi-sense forget`，核对手机地址后确认删除。运行 `sudo pi-sense pair`，选择 **Pi Sense**，检查 HID 通道 2/2 和 A/B/X/Y。Extra 1 和 Extra 2 的支持情况因手机和游戏而异。

## 常用命令

通过 SSH 登录 Pi 后执行。

| 操作 | 命令 |
| --- | --- |
| 查看状态和近期日志 | `sudo pi-sense status` |
| 生成电脑注册码 | `sudo pi-sense enroll` |
| 配对或更换手机 | `sudo pi-sense pair` |
| 重连 60 秒 | `sudo pi-sense connect` |
| 断开并停止自动重试 | `sudo pi-sense disconnect` |
| 确认设备并取消配对 | `sudo pi-sense forget` |
| 发送测试输入，按 Enter 结束 | `sudo pi-sense demo` |
| 在 Pi 本机使用键鼠 | `sudo systemctl stop pi-sense` |
| 恢复输入转发 | `sudo systemctl start pi-sense` |

## 故障排查

<details>
<summary>Android 找不到 Pi Sense</summary>

先检查已配对设备。新手机请在运行 `sudo pi-sense pair` 后 90 秒内搜索。更换后仅向新手机发送输入。

</details>

<details>
<summary>已连接但游戏没有输入</summary>

1. 用 `sudo pi-sense status` 确认两个 HID 通道均已打开。
2. 打开 Android 手柄测试应用，在 Pi 运行 `sudo pi-sense demo`。重连后观察 A 和右摇杆依次动作，按 Enter 结束。演示时暂停 USB 输入。
3. 仅演示有效时检查 **输入设备** 和接收器模式。若实体按键在测试应用中有效，请检查游戏手柄支持和设置。

</details>

<details>
<summary>Windows 应用无法连接</summary>

尝试 Pi 上 `hostname -I` 显示的局域网 IPv4。确认同一网络、服务运行以及防火墙允许电脑连接 TCP 8743。不要在路由器上转发此端口。

</details>

<details>
<summary>升级或恢复原蓝牙设置</summary>

使用 Git 安装时，在 Pi 仓库目录执行。`--update` 跳过系统包安装，不能用于首次安装。

```sh
git pull --ff-only
sudo bash scripts/install.sh --update
sudo pi-sense status
```

运行 `sudo pi-sense disable` 关闭自动启动并恢复蓝牙设置。配置和配对记录会保留。

</details>

## 开发者文档

[安装与恢复](../SETUP_KO.md) · [硬件验证](../VERIFICATION.md)（均为韩文）

<details>
<summary>从源代码构建 Windows 应用</summary>

安装 Git 和 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。在 PowerShell 中运行以下命令。已有仓库时，在仓库目录从 `dotnet` 开始。

```powershell
git clone https://github.com/kaito-kw-lee/pi_sense.git
cd pi_sense
dotnet publish desktop -c Release -o dist/windows
.\dist\windows\PiSense.exe
```

</details>

<details>
<summary>组件和本地测试</summary>

Rust [核心](../../core/src/lib.rs)计算摇杆值并生成 HID 报告。[Pi 服务](../../pi)管理 USB、蓝牙、配置和管理 API。[Windows 应用](../../desktop)使用 .NET 8 WPF。

Windows 测试需要 .NET 8 SDK、MSVC 构建工具、Rust、Python 3.11 或更高版本和 OpenSSL CLI。

```powershell
dotnet publish desktop -c Release -o dist/windows
dotnet run --project desktop -c Debug -- --render-test .tools/screens
cargo test --manifest-path core/Cargo.toml --offline
cargo build --manifest-path core/Cargo.toml --release --offline
python -B -m unittest discover -s tests -v
python -B tests/windows_client.py
```

Windows 通信测试临时使用本地 TCP 8743。在 Pi 上运行 `dbus-run-session -- python3 -B tests/agent_bus.py` 测试配对代理。

</details>

## 免责声明

Pi Sense 是一个独立的开源项目，与 Sony Interactive Entertainment、Raspberry Pi Ltd 及任何游戏发行商均无隶属或合作关系，也未获得这些公司的官方认可或赞助。

使用前，请确认游戏和平台的规则是否允许输入转换。提供某款游戏的预设并不代表该游戏允许使用此功能。用户有责任遵守相关规则。

在适用法律允许的范围内，开发者对使用 Pi Sense 导致的账号受限或封禁、数据丢失或硬件损坏不承担责任。

## 商标

- Raspberry Pi is a trademark of Raspberry Pi Ltd.
- PlayStation 和 DualSense 是 Sony Interactive Entertainment Inc. 的商标或注册商标。
- Bluetooth® 文字商标是 Bluetooth SIG, Inc. 的注册商标。
- 其他商标均归各自的权利人所有。

## 许可证

Pi Sense 采用 [MIT 许可证](../../LICENSE)。
