# ScreenDragBox

用于录屏演示的 Windows 拖框提示工具。按住左键拖动时，屏幕上实时出现一个内部透明的圆角渐变框。也可设置成按住 Ctrl、Alt、Shift 或它们的组合才触发。松手后，边框停在最终位置，默认约 500 毫秒淡出。

> ScreenDragBox is a portable Windows tray utility for live demos and screen recordings. Drag directly or hold a configurable modifier combination to show a click-through gradient outline, then release to fade it in place.

从 [GitHub Releases](https://github.com/hdwqndjabcq/ScreenDragBox/releases/latest) 下载 `ScreenDragBox.exe` 即可运行。当前版本在 Windows 11 上实测，使用系统自带的 .NET Framework，无需安装程序或管理员权限。EXE 未做 Authenticode 签名。

## 托盘控制与设置

双击托盘图标打开设置，右键托盘图标可打开设置、暂停、恢复或退出。关闭设置窗口后，程序继续在托盘运行。设置窗口打开期间暂缓绘制，编辑时可直接看渐变示例。

| 设置 | 默认值与可选范围 |
| --- | --- |
| 触发方式 | 默认「直接左键拖动」。可选 Ctrl、Alt、Shift 中的一个或多个键，例如 `Ctrl + Shift + 左键拖动`。 |
| 启停快捷键 | `Ctrl + Alt + F9` 全局启停框选。可以更换组合或选择「无」。 |
| 线宽 | 默认 4 像素，可填 1–12 像素。 |
| 配色 | 默认「循环渐变」。选「固定渐变」后，可从六组预设中选定一组。 |
| 淡出时长 | 默认 500 毫秒，可填 100–3000 毫秒。 |

保存后立即生效，并写入 `%LOCALAPPDATA%\ScreenDragBox\settings.json`。保存配置前先尝试注册新快捷键，遇到冲突时在设置页提示，并保留原有配置和绑定。

选择组合键后，先按住选定的键，再按下左键拖动。程序在左键按下时判断是否触发。中途补按修饰键不会开启这次框选，已触发的框选会持续到松开左键。使用旧版配置升级时，触发方式默认保持直接左键拖动。

## 适用场景与同类工具

ScreenDragBox 适合操作软件时顺手框出讲解区域。一次拖动完成提示，松手开始淡出。普通应用仍可收到原来的鼠标操作。桌面空白处的系统选框单独处理。录制同一系列视频时可固定配色，临时演示也可让低饱和渐变逐次轮换。

| 项目 | 侧重点 |
| --- | --- |
| [VPoint](https://github.com/Johann-Valderrama/sfpoint.win) | 矩形、箭头、手绘等标注可以自动淡出。矩形通过 `Alt+R` 进入对应工具模式。 |
| [Desktop Drawer](https://github.com/andronia/desktop-drawer) | 支持矩形、光标聚光和自动淡出，通过工具栏或快捷键进入绘图模式。 |
| [Penlight](https://github.com/Ramonvdo/penlight) | 提供渐变绘图、聚光、缩放和白板，绘图时可切换为与底层应用交互。 |
| [PowerToys Mouse Highlighter](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/modules/mouseutils/mousehighlighter.md) | 强调光标位置和点击反馈，典型提示形状是光标周围的圆。 |

本项目的优势集中在这个工作流的组合：左键拖动直接提示区域，边框立即淡出，普通窗口的鼠标操作仍继续，工具以单个便携 EXE 交付。上面的对照依据各项目文档。性能数据只比较 ScreenDragBox 自身的两个版本。

## 技术栈与源码入口

| 模块 | 技术 | 职责 |
| --- | --- | --- |
| [Program.cs](Program.cs) | C#、Windows Forms、`Mutex` | 启动 STA 消息循环，提供托盘菜单，控制单实例、框选状态、调色板和淡出 |
| [GlobalMouse.cs](GlobalMouse.cs) | Win32 `WH_MOUSE_LL`、P/Invoke | 接收全局左键和移动消息，读取物理屏幕坐标，按需把事件传给后续钩子 |
| [FrameOverlay.cs](FrameOverlay.cs) | GDI+、Win32 分层窗口 | 绘制并合成抗锯齿圆角渐变边框，管理四块位图及原生窗口资源 |
| [FramePalette.cs](FramePalette.cs) | `System.Drawing.Color` | 为预览与实际边框提供相同的渐变端点 |
| [DesktopMarquee.cs](DesktopMarquee.cs) | Win32、Microsoft Active Accessibility（MSAA） | 识别 Windows 桌面空白区域，阻止原生拖选并补发普通点击 |
| [SettingsWindow.cs](SettingsWindow.cs) | Windows Forms | 提供触发方式、启停快捷键、线宽、配色和淡出设置 |
| [AppSettings.cs](AppSettings.cs) | .NET Framework JSON 序列化 | 加载默认值，用临时文件和替换操作保存用户配置 |
| [HotKeyWindow.cs](HotKeyWindow.cs) | Win32 `RegisterHotKey` 和 `WM_HOTKEY` | 通过消息窗口接收全局快捷键，保存成功后切换绑定 |
| [ScreenDragBox.manifest](ScreenDragBox.manifest) | Windows 应用清单 | 声明 `asInvoker` 和 `PerMonitorV2` DPI 感知，使用当前用户权限启动 |
| [build.ps1](build.ps1) | PowerShell、.NET Framework `csc.exe` | 把源码、图标和清单编译进单个 GUI EXE |

Windows Forms 提供托盘图标、菜单、定时器和消息循环。本工具只需要这些常驻界面组件，因此现版采用 WinForms。覆盖层通过 Win32 管理位置、层叠、鼠标穿透和逐像素透明度，GDI+ 负责画圆角与渐变。各部分都使用 Windows 桌面 API 或 .NET Framework 自带程序集，构建过程无需还原 NuGet 包，运行依赖系统上的 .NET Framework。

## 从鼠标输入到淡出

```mermaid
flowchart LR
    A[按下左键] --> H{符合触发方式}
    H -->|否| I[按原方式处理鼠标输入]
    H -->|是| B{从按下点移动达到 5 像素}
    B -->|是| C[更新矩形并实时画框]
    B -->|松开且未达到门槛| D[结束点击]
    C -->|继续移动| C
    C -->|松开左键| E[用松开位置确定最终边框]
    E --> F[原地淡出 500 毫秒]
    F --> G[隐藏覆盖层]
```

1. `GlobalMouse` 监听 `WM_LBUTTONDOWN`、`WM_MOUSEMOVE` 和 `WM_LBUTTONUP`，把坐标交给 `TrayApplication`。普通输入调用 `CallNextHookEx`，让系统和其他应用继续处理。[Microsoft Learn：LowLevelMouseProc](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelmouseproc)
2. 左键按下时根据配置检查修饰键，并为符合触发条件的手势记录起点。当横向或纵向位移首次达到 **5 个物理像素**时，开始绘制。在循环模式下，此时切换到下一组渐变。矩形左上角分别取两点坐标的最小值，宽高取两点的坐标差绝对值加 1。由此支持四个拖动方向，同时包含两个端点。[Microsoft Learn：GetAsyncKeyState](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getasynckeystate)
3. 首次形成矩形时，鼠标钩子向界面线程投递绘制请求，消息循环处理请求后即可画首帧。连续移动时，程序合并输入并在两次拖拽绘制间保留约 **8 毫秒**的间隔，定时器补画间隔内尚未提交的最后一次变化。没有待画内容时停止刷新，已绘制的边框保持可见。松开时用释放位置确定最终矩形，再由 **15 毫秒**定时器和 `Stopwatch` 驱动线性淡出。
4. 淡出完成后停止定时器并隐藏覆盖层。若下一次拖动在淡出结束之前达到门槛，新框会接替旧框。托盘暂停会立即隐藏当前边框。

## 圆角、透明与渐变

`FrameOverlay` 使用内外两个圆角矩形构造空心路径。正常大小时，边框采用设置中的线宽，默认 **4 个物理像素**，外圆角半径为 **11 个物理像素**。小框会收细边线并限制圆角半径，给中间留出透明区域。纯水平或垂直拖动仍会绘制成可见的细条。

覆盖层由上、下、左、右四个分层窗口组成。每块只为边框附近分配 32 位 DIB 位图，共用同一套圆角路径和左上到右下的渐变坐标。这样四边可以接成完整边框，位图所占空间随边长增长。拖动时复用位图和 GDI+ 绘图对象，只清理本帧用到的范围。超出容量时分档扩容，减少连续拉伸造成的重复分配。`UpdateLayeredWindow` 用预乘 Alpha 合成，每个像素的透明度负责空心区域和抗锯齿边缘，整窗 Alpha 负责淡出。淡出期间复用已经绘制好的位图。窗口保持置顶和鼠标穿透，显示时不改变焦点。[Microsoft Learn：UpdateLayeredWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-updatelayeredwindow) · [Microsoft Learn：BLENDFUNCTION](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-blendfunction)

循环模式按 **雾蓝 `#5D84B1` → 陶橙 `#C68B61` → 灰青 `#539C90` → 灰紫 `#9A7BA9` → 苔绿 `#819865` → 灰玫瑰 `#BE7889` → 雾蓝** 循环。相邻两个颜色组成一次框选的渐变，因此第二次从第一次的结束色继续。普通点击不推进调色板，重启后循环模式从雾蓝到陶橙开始。固定模式每次用同一组端点，重启后继续采用保存的配色。

## 拖框响应优化

前一版已在光标静止时停表。形成矩形或重新移动时，仍由约 15 毫秒的 WinForms 定时器处理下一帧。此次优化的目标是让拖框尽快跟随鼠标，同时避免输入频率过高时积累过期坐标。

1. **缩短输入路径。** 鼠标钩子在左键未按住时直接传递移动消息。需要跟踪时，只读取 Win32 事件中用到的字段，省去整份结构的封送。[GlobalMouse.cs](GlobalMouse.cs)
2. **优先提交最新矩形。** 首帧通过 `BeginInvoke` 交给界面消息循环。已有请求排队时，新输入只覆盖最新矩形。连续拖动用 `Stopwatch` 控制约 8 毫秒的最小提交间隔，间隔内的最后一次变化交由定时器补画。静止时保留边框并停止刷新，松手后由定时器按实际时间驱动淡出。[Program.cs](Program.cs)
3. **复用绘图资源。** 每条边保留位图与 GDI+ `Graphics`，只清理当前提交区域。需要更大位图时，容量至少增长到原来的约 1.5 倍，再向上按 16 像素对齐。这样可减少连续拉伸造成的重复分配，代价是保留一些备用容量。[FrameOverlay.cs](FrameOverlay.cs)

### 优化前后实测

Windows 11 单屏，工作区 2560 × 1516，32 个逻辑处理器，线宽 8 像素，淡出 500 毫秒。旧版已启用按需刷新。用同一套模拟鼠标输入对两个版本各跑两轮。每轮先做 35 次间隔移动，随后连续拖动约 5 秒。

| 指标 | 优化前（两轮） | 优化后（两轮） |
| --- | --- | --- |
| 移动到边框更新的中位延迟 | 16.96 / 16.89 ms | **1.26 / 1.20 ms** |
| 移动到边框更新的 P95 延迟 | 18.43 / 17.59 ms | **2.23 / 1.85 ms** |
| 连续拖动中观测到的右边缘更新数 | 304 / 301 | **321 / 320** |
| 连续拖动进程 CPU 时间 | 281.3 / 406.3 ms | 218.8 / 343.8 ms |

每轮连续拖动发送了 321–322 次移动。延迟从模拟输入提交前计到 Win32 报告边框窗口达到目标位置。更新数由采样观测，CPU 时间只统计本进程。这组数据支持本机边框响应改善。CPU 样本波动较大，实际屏幕呈现和录屏成片的延迟还需分别验证。[测量程序](tools/MeasureUsage.cs)

## Windows 桌面蓝色选区

Windows 桌面的原生选区由 Explorer 绘制，程序自己的逐像素透明只控制提示层。`DesktopMarquee` 先用 `WindowFromPoint` 和窗口类判断是否命中桌面视图，再用 `AccessibleObjectFromPoint` 查询控件角色，以区分桌面空白区域和图标。识别依赖 Explorer 的窗口结构和 MSAA 角色。窗口探测失败或角色不匹配时，事件按普通路径传递。`SendMessageTimeout` 为窗口探活设置了 20 毫秒超时，后续 MSAA 查询仍在钩子所在的 STA 线程同步执行，其耗时取决于 Explorer 的响应。[Microsoft Learn：AccessibleObjectFromPoint](https://learn.microsoft.com/en-us/windows/win32/api/oleacc/nf-oleacc-accessibleobjectfrompoint)

手势符合触发方式且按下点在桌面空白处时，钩子暂缓向系统交付左键按下和松开。形成拖动时，两条消息都由程序消费，Explorer 无法从这次按下开始绘制原生选区。若只发生一次点击，程序在钩子回调返回后确认光标仍位于同一桌面的空白处，再用 `SendInput` 补发一对按下和松开。补发事件带标记，防止钩子把它再次当成新手势。组合键模式下，未触发的空白处拖动仍由 Explorer 处理。其他应用自行绘制的选区仍由该应用控制。

## 构建与验证

在仓库根目录运行以下命令。若正在运行该输出文件，先从托盘退出再重新构建。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

生成文件为 `publish\ScreenDragBox.exe`。使用 `-OutputDirectory` 可以将构建输出写到单独的测试目录。

[VerifyDesktop.cs](VerifyDesktop.cs) 是桌面集成验证程序。它会启动并关闭自己的应用实例，模拟真实鼠标输入并采样屏幕像素。运行前退出托盘里的已有实例，并暂时停止操作鼠标。桌面模式在需要时会临时最小化窗口，结束后恢复。

```powershell
New-Item -ItemType Directory -Path .verify -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
& $compiler /nologo /warnaserror+ /target:exe /optimize+ /platform:anycpu `
    /out:.verify\VerifyDesktop.exe /win32manifest:ScreenDragBox.manifest `
    /reference:Accessibility.dll VerifyDesktop.cs DesktopMarquee.cs
if ($LASTEXITCODE -ne 0) { throw '验证程序编译失败。' }
.\.verify\VerifyDesktop.exe .\publish\ScreenDragBox.exe .\.verify\captures
if ($LASTEXITCODE -ne 0) { throw '白底窗口验证失败。' }
.\.verify\VerifyDesktop.exe --shell .\publish\ScreenDragBox.exe
```

| 实测环境 | 验证结果 |
| --- | --- |
| 本机 Windows 白底测试窗口 | 原地按住及轻微抖动不出框。小框内部透明，边框随四向拖动更新，渐变在相邻两次框选间接续，松开原地淡出，底层窗口收到点击和拖动并保有焦点。 |
| 本机 Windows 桌面空白处 | 钩子观察确认拖拽的左键按下和松开被拦截，普通点击补发一次按下和一次松开。 |
| [VerifySettings.cs](VerifySettings.cs) 使用临时配置 | 验证快捷键启停、占用提示、设置持久化、写入失败保留旧配置，以及固定配色、线宽和淡出时长应用到实际边框。 |
| 触发方式回归测试 | 验证直接拖框、完整组合键触发、缺键和晚按时放行，以及左键松开后淡出。Windows 桌面测试覆盖了未触发时放行和触发时抑制原生选框。 |

现有结果来自单屏桌面采样和输入事件检查。不同录屏软件的捕获模式、双屏混合缩放尚待实测。系统录屏软件能否录到覆盖层取决于它选用的捕获方式。

要复测拖框响应，先编译测量工具，再传入运行中 ScreenDragBox 的进程 ID。对照时用相同的屏幕尺寸和设置，每次只运行一个版本。`--motion` 使用固定的测试坐标，建议使用至少 1500 × 1000 的桌面工作区。执行期间暂时停止操作鼠标。

```powershell
New-Item -ItemType Directory -Path .verify -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /warnaserror+ /target:exe /optimize+ /platform:anycpu `
    /main:MeasureUsage /out:.verify\MeasureUsage.exe /win32manifest:ScreenDragBox.manifest `
    /reference:Accessibility.dll VerifyDesktop.cs DesktopMarquee.cs tools\MeasureUsage.cs
if ($LASTEXITCODE -ne 0) { throw 'Performance harness failed to build.' }
.\.verify\MeasureUsage.exe (Get-Process -Name ScreenDragBox).Id --motion
```

## 后续方向

1. **录屏和多屏验收。** 记录 OBS 显示器采集与窗口采集的实际回放，并验证不同缩放比例之间的跨屏拖动。
2. **桌面按下延迟。** 单独测量空白处按下时 Explorer 查询的耗时，依据长尾数据评估怎样缩短等待，同时保留桌面图标操作和原生选框抑制。
