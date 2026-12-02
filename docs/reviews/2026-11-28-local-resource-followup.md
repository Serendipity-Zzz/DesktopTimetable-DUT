# 2026-11-28 · 设置驻留与课表刷新复测

本轮对应 PRD F19、A16、A17 和 SSD S14 的资源预算。使用独立 Debug 构建、虚构 40 条课程和新的数据目录。显示环境为 Windows 11、2560×1600、150% 缩放。所有桌面测试操作都限定在新建实例的窗口或专用 IPC，正式预算继续按 PRD 的 Release 和硬件矩阵验收。

## 本地改动

- 当天时间向前推进且未到最近课程开始或结束时，沿用今日投影。跨日、同日向后调时、课程边界以及数据或校历替换时重新计算。课表的背景层在材质或视口变化时更新，普通前景重绘继续复用背景层。
- 设置窗口关闭时提交待处理的预览并卸载界面内容。WPF 在显示原生窗口时会读取图标解码器的尺寸帧，图标改为在同一 UI dispatcher 内复用。
- 隔离构建使用实际 worker 输出路径，支持 `--artifacts-path`。测量脚本从同一构建准备固定副本，支持材质与四态循环、按 PID 和启动时间核验的驻留扫描，以及单独的长测采样。

## 同场景设置对照

两版各运行一次。访问四页并返回首页，再预热设置窗口一次、采集 60 秒基线、开关 30 次、回稳 60 秒、另采集 60 秒并在退出前读取托管堆。两次均正常退出，设置循环未改写设置文件，各次运行前后的数据库和程序集散列分别一致。

| 指标 | 修改前 | 修改后 |
| --- | ---: | ---: |
| 循环前末样本 Private Bytes / 工作集（MiB） | 83.26 / 165.16 | 77.49 / 158.02 |
| 回稳后末样本 Private Bytes / 工作集（MiB） | 87.02 / 175.69 | 98.84 / 188.70 |
| 回稳后 60 秒 P95 Private Bytes / 工作集（MiB） | 87.48 / 176.09 | 94.87 / 181.36 |
| 同窗口 P95 私有工作集（MiB） | 58.35 | 63.87 |
| 同窗口 P95 句柄 / 线程 / GDI / USER | 795 / 22 / 77 / 62 | 800 / 22 / 77 / 62 |
| 堆快照中的设置窗口 / 有 GC 根的窗口 / 图标解码器 | 2 / 1 / 1 | 8 / 1 / 1 |

两次短采样的默认毛玻璃工作集均超过 150 MiB 警戒线。修改后这次采样的 Private Bytes 和工作集更高，设置驻留优化未取得下降证据。各有一个窗口通过 UI Automation 代理到达，其余窗口在快照中无根。GPU 计数缺少该 PID 的有效样本，保留为空。测量过程未强制回收或裁剪工作集。

使用固定时钟和同一虚构课表，预热后执行 100,000 次同日且未经过课程边界的刷新。当前 UI 线程每次平均托管分配从约 1,152 字节降到 0 字节。此数值仅对应该刷新分支。

## 功能复验

- 液态、实色、轻透磨砂经设置入口切换 3 轮，每次确认配置已保存以及 GPU 边缘窗口按预期隐藏或恢复。独立程序执行 100 轮固定、移动、侧边收起、悬浮球及恢复，逐次确认窗口可见性和存储状态。恢复经该实例专用 IPC，侧边悬停命中留给独立验收。程序正常退出，数据库和运行文件散列一致。原始证据在 `artifacts/review-resource-98821df373d5484e881da7eb9d484976/report.json`。
- 另一次隔离运行验证设置写入失败、原文件保护、关闭弹窗重试及恢复去重。原始证据在 `artifacts/review-resource-56ab083a28004c0ca4453f89d31e2bc2/report.json` 的 `settingsRetry`。该次随后因材质选择器自动化定位失败提前结束，重跑材质部分见上一条。
- WebView2 取消试验复现 worker 已退出、Job 仍列出 worker 自身 PID 的情况。父程序在确认 worker 退出后只统计剩余子进程。复测 10 轮均创建 WebView2 控制器并在取消后退出，耗时 302–388 毫秒，记录到的浏览器进程全部退出，强制回收计数为 0。每轮使用新浏览器目录和本机回环代理，未输入账号凭据。证据在 `artifacts/review-20261128/browser-probe-output/verified.jsonl`。[Windows Job 进程列表](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_process_id_list) · [WebView2 环境覆盖](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2environment.createasync)

## 证据与门槛

- 设置对照原始证据位于 `artifacts/review-resource-4b0135a34e614bbba261947043f3b799/` 和 `artifacts/review-resource-2f644eab74cb42fd94e4739f03e300d5/`，包含 `owner.json`、`report.json`、堆摘要和根引用。
- 独立构建、TRX 和时钟分配试验位于 `artifacts/review-20261128/`。旧版 11 项 `TextProtectionTests` 失败可复现，涉及按钮／文字像素对比及透明度边界。跨 dispatcher 图标崩溃和课程详情验收用例定位错误已修复。
- G1 保留旧设计文档记载的本人导入和十轮浏览器退出线索。当前没有用于重验的个人会话或原始验收报告。G2 有本轮独立窗口及相关自动化测试证据，物理多屏和完整桌面命中矩阵待验证。G3 有节电消息组件证据，真实系统节电、休眠及 GPU 归因仍开放。
- 旧中断的耐久样本经 `summarize-endurance.ps1` 检查，只覆盖约 60 秒。完整覆盖为 `false`，增长是否达标为空。旧样本保留原 PID 和版本。
- 按用户指示，暂缓继续收敛内存及启动 24 小时长测。真实系统节电、休眠恢复、物理多屏和学生活跃会话仍列为待验收。

## 非内存功能续测

- 今日按钮、当天列标题和按下或固定的指令按钮在 WPF 像素合成中恢复可读性。原有 11 项失败已消除，覆盖 45% 前景透明度上限后的 25 项对比度检查通过。独立 Debug Windows 回归 134 项全部通过，包含节电消息、恢复和图标文件共享用例。结果见 `artifacts/review-20261128/tests/functional-windows-final.trx`。
- 真实鼠标单屏测试使用 150% 缩放和物理坐标。置顶层四边各通过悬停打开、回入取消关闭、关闭反转、设置弹窗暂停、失焦与正常退出检查。桌面层左边经过测试遮挡窗时保持收起，另三边的测试遮挡窗被前台应用覆盖。四个桌面层的无遮挡悬停待测。有记录的 38 项检查均通过，报告保留未执行分支。见 `artifacts/review-20261128/functional-edge-final/edge-interaction.json`。
- 通过真实鼠标在右侧置顶面板按住设置按钮，再移出窗口。移出超过一秒保持面板，松开后等待重新计时，设置命令取消，面板随后收起。5 项检查通过，实例正常退出。见 `artifacts/review-20261128/functional-edge-capture/edge-capture.json`。
- 独立实机节电观察持续 5 分钟，采到节电关闭时课表、实时毛玻璃和 GPU 边缘窗口均存在。观察窗口内未取得完整开关序列或睡眠唤醒证据，测试 PID 已正常退出。见 `artifacts/review-20261128/actual-power-8d1013cef23c4da185b21834c4e5892e/result.json`。

### 导入、设置和手动恢复

- 独立程序通过 14 项原生窗口与设置可访问性检查，包含 150% 缩放下的 780×468 DIP 布局、固定状态的穿透样式、毛玻璃窗口不激活及穿透样式、设置页切换、滚动、缩放控件和正常退出。见 `artifacts/review-20261128/functional-visual/visual-smoke.json`。
- 虚构 JSON 导入后，校历设置保存和重启恢复正常。重置恢复源校历，数据库散列保持一致。关闭设置后悬浮球会话继续运行，同目录单实例命令可恢复课表。见 `artifacts/review-20261128/functional-calendar/calendar-settings-ui.json`。
- 数据管理和恢复通过 21 项检查。错误文件导入保留原缓存，UI 错误代码与脱敏报告关联，且报告不包含测试账号、课程内容或文件路径。手动修复恢复桌面层与已有课表，材质重建替换了实时合成窗口，两次恢复事件均有日志证据。见 `artifacts/review-20261128/functional-recovery/recovery-ui.json`。

### G1/G2/G3 门槛核对

| 门槛 | 已取得证据 | 待验收条件 |
| --- | --- | --- |
| G1 当前数据链路 | SSD 记录曾完成校园网本人导入。本轮可复现虚构 JSON 导入和失败保护、脱敏导出及隔离 WebView2 退出。 | 本人最新课表、真实空结果和错误矩阵、校外及 WebVPN。旧验收报告在当前工作区缺失。 |
| G2 桌面生命周期 | 单屏 150% 四边置顶悬停、桌面层遮挡、按钮捕获、受控跨进程穿透、四态恢复、原生鼠标拖动及物理托盘退出。 | 桌面层无遮挡真实命中、跨进程穿透的完整矩阵、Win+D、Explorer 实际重启、物理多屏及锁屏。 |
| G3 视觉与资源 | 局部合成对比度、三种材质切换、四态材质窗口恢复、拖动时释放和恢复液态层、动态和静态受控背景、节电消息路径。 | 真实节电开关、睡眠恢复、实机壁纸矩阵和静态系统壁纸下的完整程序对照。内存、显存预算和 24 小时耐久继续暂缓。 |

### 三档缩放实测

- 2026-12-02 在单屏 150% DPI 上启动 0.26.1-dev 对应的独立 Debug 程序，使用虚构的 40 门课程缓存。从设置依次切换 80%、120%、100%，课表窗口得到 936×562、1404×842、1170×702 物理像素，符合 780×468 DIP 等比换算及像素取整。实时毛玻璃与课表矩形一致，四个按钮都在课表范围内且从左到右无重叠。缩放逐次写盘，数据库散列一致，实例正常退出。完整课程可读性和 100%／200% 物理 DPI 另验。见 `artifacts/review-20261128/layout-0261-2ca3a200e4204d85871a17df114f67cb/result.json`。

### 四态循环对象计数

- 重读 100 轮液态边缘旧记录。句柄数在单轮之间有增有减，从第 1 轮恢复时的 1615 增至第 100 轮的 2060，回稳末样本为 1585。此前材质切换回稳末样本为 1075；这两个时点的线程数为 78 和 79，GDI 对象为 82 和 116。见 `artifacts/review-20261128/scene-objects-0261/historical-counters.json`。
- 2026-12-02 用相同 0.26.1-dev Debug 构建、同一虚构课程负载和独立数据目录重做对照，每种材质先预热一轮、取 20 秒基线，再完成 30 轮固定、移动、侧边收起、悬浮球及恢复，最后回稳 60 秒。液态边缘的恢复句柄中位数在三组 10 轮中依次为 1054.5、1109、1141，回稳末十秒中位数 1129，基线 1005.5。普通毛玻璃依次为 710、710、707，回稳末十秒为 688，基线 702。末段相比基线，液态／普通毛玻璃 GDI 对象为 106／112 对 104／104，线程及 USER 对象均下降。两实例真实窗口状态逐次确认，均正常退出，数据库和构建散列一致。源记录和汇总位于 `artifacts/review-20261128/scene-objects-0261/`。采样限定为对象计数。液态边缘的句柄增长需要进一步按类型归因；本轮观察尚不能判定长期泄漏。

- 同一构建再做各 15 轮，Windows 进程快照仅读取隔离实例的句柄及对象类型。液态边缘由 1001 增至回稳后 1061，主要增加 30 个 Mutant、30 个 Section、17 个 ALPC Port；线程与事件句柄减少，三种已分类的 `Dxgk*` 句柄数量不变。普通毛玻璃由 705 降至 690。单独调用产品 `CaptureInterop.Device()` 创建并释放 D3D11 捕获设备 30 次后，Mutant、Section 数量保持不变，ALPC Port 由 5 降至 3。该对照未启动 WGC 捕获会话或创建合成输出，剩余路径尚待归因。第一次快照因结构长度参数失败，普通毛玻璃第一次因未进入移动态退出，两次实例均正常停止，后续完整重测通过。见 `artifacts/review-20261128/scene-handle-types-0261/comparison.json` 和 `device-only-0dcd6266c9ff40f5a505815f1aacb114/result.json`。[Windows 进程快照句柄结构](https://learn.microsoft.com/en-us/windows/win32/api/processsnapshot/ns-processsnapshot-pss_handle_entry)

- 进一步在独立进程中拆分 WGC 捕获与合成输出，各以一次预热后再跑 15 轮。每轮确实收到捕获帧或呈现交换链。每轮创建新设备时，两条路径回稳后均增加 15 个 Mutant 和 15 个 Section。显式释放 `GraphicsCaptureItem` 的 COM 包装后计数完全相同。只复用设备、每轮仍创建与关闭捕获会话时，Mutant 和 Section 均无增长，仍留下 12 个 Event 及其他少量对象；合成输出只复用设备时，Mutant 无增长，Section 增加 2 个。复用组的基线句柄数更高。五个独立进程均正常退出。这些对照指向实际使用并反复创建图形设备的路径，具体系统对象的所有者和完整程序的设备收放策略仍待验证。见 `artifacts/review-20261128/scene-handle-types-0261/subsystem-comparison.json`。

### 缓存异常与实机合成

- 损坏数据库、未来 schema、无效数据集、设置文件锁及后台启动失败合计 45 项通过。前三种均保留原文件，提供脱敏报告，外部修复后允许重新读取。原脚本可能把文件对话框的临时写入探测当作最终导出，已改为等待可解析的诊断报告。见 `artifacts/review-20261128/functional-school-failure/cache-recheck/cache-recovery-ui.json`。
- 虚构限流期限跨设置写盘和重启保留，到期恢复手动刷新入口且没有启动 worker。见 `artifacts/review-20261128/functional-school-failure/school-cooldown-ui.json`。
- 用产品的 `LiveBackdropSurface` 覆盖另一测试进程的红蓝背景，窗口层级核验通过，`WindowFromPoint` 命中下方进程，前台焦点保持。关闭合成窗口后读回正确的源色。合成窗口可见时两组像素均为 `#FF0D0D0D`，同进程和跨进程结果一致。该探针通过 `GetPixel` 读回测试像素，当前证据无法区分最终桌面画面和读回路径差异，背景随动保留在待验收。见 `artifacts/review-20261128/functional-backdrop/cross-process-hit.json`。[Microsoft HostBackdropBrush 文档](https://learn.microsoft.com/en-us/uwp/api/windows.ui.composition.compositor.createhostbackdropbrush)

### 2026-11-29 合成与离线适配器复验

- 改用 DXGI Desktop Duplication 读取每个阶段新呈现的一帧，每次只复制经过测试窗口层级核对的一个像素到 CPU。合成窗口隐藏时，读到红 `#FFFF0000` 与蓝 `#FF0000FF`；显示时均为 `#FF0D0D0D`。普通层和置顶层结果一致，DXGI 未报告内容遮蔽，鼠标命中仍传到下方测试进程。该证据确认当前会话中、隔离使用产品合成组件时背景随动未达到验收条件。完整桌面实例及其他显示环境仍需验证。探针和两份日志位于 `artifacts/review-20261128/functional-backdrop/`。
- Infrastructure.Tests 中教务响应、课表映射、节次、导入边界与 WebVPN 地址转换共 81 项离线检查通过。覆盖本地响应样本和错误输入。当前学校服务、本人登录、真实 WebVPN 仍缺实测证据。见 `artifacts/review-20261128/tests/g1-offline-adapter.trx`。
- 完整 Debug 课表使用单独的虚构数据目录，经右侧置顶条的真实鼠标悬停进入展开状态。在课表无文字处核对窗口层级并用 DXGI 读取一个像素。默认 80% 背景透明度时，红底和蓝底均为 `#FF333333`。95% 时两者均为 `#FF0D0D0D`。实色对照两者均为预期的 `#FFF3F4F6`。三个实例退出后，同一位置恢复蓝色 `#FF0000FF`，测试期间前台焦点保持，程序均正常退出。证据为 `artifacts/review-20261128/functional-backdrop/product-dxgi-default.log`、`product-dxgi.log`、`product-dxgi-solid.log`。结论限于当前 Windows 会话下的实机配置。
- 根因对照在 Windows 11 26200 进行。系统报告透明效果开启、高对比度关闭、节电关闭，Win32 未标记远程会话。扩展 DWM 窗口框架并在显示后重新设置 HostBackdropBrush 属性，分别保留和去除 layered 样式，结果均为固定染色。改用 `WS_EX_NOREDIRECTIONBITMAP` 的探针也读到固定染色。在同一测试宿主隐藏合成视觉、切换 DWM 的系统 Acrylic 后，红蓝两次都读到白色。各方案均未达到背景随动验收，生产材质代码未据此更改。状态和日志位于 `artifacts/review-20261128/functional-backdrop/` 的 `system-state.json`、`dxgi-extended-*.log`、`dxgi-no-redirection.log` 与 `dxgi-system-acrylic.log`。[DWM 框架扩展](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmextendframeintoclientarea) · [DWM 系统背景类型](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type) · [Windows 透明效果状态](https://learn.microsoft.com/en-us/uwp/api/windows.ui.viewmanagement.uisettings.advancedeffectsenabled)
- 隔离复制实际毛玻璃宿主后，对照了创建时直接设置 layered、创建时直接设置 `WS_EX_NOREDIRECTIONBITMAP`，以及后者将 Composition 目标置于窗口子层之上的三种初始化路径。三组均读取到正确的无遮挡红蓝基线，毛玻璃覆盖后红蓝两次读回都为 `#FF0D0D0D`。跨进程命中和前台焦点保持。结果排除了本轮所测的初始化时机和目标层切换，仍无法给出背景随动根因。见 `artifacts/review-20261128/functional-backdrop/creation-layered.log`、`creation-no-redirection.log` 和 `creation-no-redirection-above.log`。
- 在普通 Win32 顶层窗口上，以黑色 GDI 背景、扩展 DWM 框架和 `DWMSBT_TRANSIENTWINDOW` 建立独立系统 Acrylic 对照。DWM 成功读回背景类型 3，DXGI 样本中无遮挡时红蓝正确，开启系统 Acrylic 后两次均为 `#FFD3D3D3`。原前台焦点保持，测试窗口正常退出。该结果说明当前会话下的固定颜色现象也出现在独立普通 Win32 宿主，仍需在其他显示环境核对。见 `artifacts/review-20261128/functional-backdrop/reference-acrylic.log`。[Windows 系统 Acrylic 配置](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type) · [Win32 DWM 框架](https://learn.microsoft.com/en-us/windows/win32/dwm/customframe)
- 微软文档指出背景 Acrylic 在失焦时可能回退到实色。因此在独立参考窗允许激活的条件下重新比较，采样红、蓝两帧时均确认参考窗处于前台。两次仍为 `#FFD3D3D3`，而无遮挡红蓝基线正确。参考窗关闭后原窗口自动回到前台。对照表明当前测试环境中，仅将普通 Acrylic 窗口激活仍无法恢复随动。见 `artifacts/review-20261128/functional-backdrop/reference-acrylic-active.log`。[Windows Acrylic 回退条件](https://learn.microsoft.com/en-us/windows/apps/design/style/acrylic)
- 在隔离的 HostBackdropBrush 宿主中保留产品的 layered、鼠标穿透和无激活样式，由另一自建窗口取得焦点后将该宿主置于前台。两次合成采样均确认宿主是前台 HWND，红蓝结果仍均为 `#FF0D0D0D`，无遮挡控制值正确，跨进程命中仍向下穿透。关闭测试窗口后原前台焦点恢复。见 `artifacts/review-20261128/functional-backdrop/host-backdrop-active.log`。

- 只读查询确认 DWM 合成已启用，Windows 透明效果开启，当前会话未开启高对比度且未被标记为远程会话。DXGI 枚举到唯一连接桌面的输出 `DISPLAY1`，由 NVIDIA GeForce RTX 5060 Laptop GPU 驱动。桌面测试进程调用 `CompositionCapabilities.GetForCurrentView()` 返回 `0x80070005`，未取得效果支持或性能标记。证据见 `artifacts/review-20261128/functional-backdrop/system-state.json` 和 `composition-capabilities.json`。[Windows 合成能力 API](https://learn.microsoft.com/en-us/uwp/api/windows.ui.composition.compositioncapabilities.getforcurrentview)

- 2026-12-02 针对用户截图中的 `#121212` 黑底做同进程自建背景对照。保留同一无重定向窗口和同一染色参数，仅添加 `HostBackdropBrush` 时，红蓝样本均为 `#0D0D0D`，黑白条纹差值从 765 变为 0。无背景画刷的半透明染色对照仍能看见后方红色与蓝色，读回分别为 `#FF0D0D`、`#0D0DFF`，鼠标穿透与原前台焦点保持。标准 `BackdropBrush` 样本保留条纹差值 726，接近直接观察的 765；该组采样期间前台焦点变化，不能据此验证焦点行为或真实虚化。另一些测试被浏览器或 Shell 覆盖窗口挡住，已停止读回。当前结果把黑底复现定位到本机 `HostBackdropBrush` 路径，Windows 合成器内部触发条件仍未知。半透明染色仅用作对照。见 `black-stripe-host.log`、`black-stripe-standard.log` 和 `black-tint-noredirection-final.log`，均在 `artifacts/review-20261128/functional-backdrop/`。[Windows HostBackdropBrush 行为](https://learn.microsoft.com/en-us/uwp/api/windows.ui.composition.compositor.createhostbackdropbrush)

### 课表窗口跨进程真实输入

- 使用产品 `DesktopLayer` 覆盖另一测试进程的非激活窗口。每种状态先恢复两扇测试窗口的层级，核对操作系统命中的 HWND，再在该位置发送一次实际鼠标点击。固定、解锁、重新固定并改变 WPF 窗口透明度时，收到点击的窗口依次为下层、课表层、下层，另一扇窗口均未收到点击。三次点击均保持前台焦点，鼠标位置复原，测试进程正常退出。这是受控层级下的输入行为证据，实际 Explorer 桌面层矩阵仍待验收。见 `artifacts/review-20261128/functional-backdrop/layer-input.log`。

### 原生电源消息与实际合成对象

- 在独立 STA 窗口中运行产品 `NativeHostGroup`，液态边缘只使用另一测试进程的自建背景。先确认 D3D11 纹理和边缘 HWND 存在，再向测试 HWND 发送节电开关、锁屏、睡眠、自动及交互唤醒和解锁消息。节电开启时，课表保留，毛玻璃和 GPU 边缘窗口移除，纹理引用、关联、订阅和计时器均释放。节电关闭后按原偏好恢复。锁屏期间收到唤醒仍保持隐藏，解锁先恢复侧边条，再由展开操作恢复合成。8 项检查均通过，无宿主异常，测试进程已退出。Windows 实际节电开关及真实睡眠动作仍待验证。见 `artifacts/review-20261128/functional-backdrop/native-power.log`。

- 2026-11-29 11:24 开始用完整 Debug 程序监听实际系统节电状态，虚构数据启用液态边缘。观察期内记录了节电关闭、课表和两种合成窗口可见的基线，未观测到节电开启或系统恢复事件。实例正常退出，数据库散列保持一致。见 `artifacts/review-20261128/actual-power-4030df55a92142e28f8d8c81d086c2db/result.json`。

### 液态边缘 GPU 成像

- 沿用隔离的原生宿主及独立测试窗口，驱动背景重绘后，从产品 D3D11 边缘纹理读取边缘和中心各一个像素。预乘边缘像素由 `#42420101` 变为 `#42010142`，中心始终是 `#00000000`。把折射强度设为 0 后，GPU 纹理、增强窗口、关系和计时器释放，普通毛玻璃窗口仍存在。恢复原强度后 GPU 路径重新启用。这项验证覆盖液态边缘输出，普通毛玻璃背景随动的失败保持待验收。见 `artifacts/review-20261128/functional-backdrop/gpu-optics.log`。

### 空闲 CPU 和 GPU 引擎活动

- 在三个独立 Debug 实例中载入同一套虚构课表，各等待材质窗口就绪、预热 5 秒、采样约 21 秒。实色、轻透磨砂、液态边缘的进程 CPU 时间分别增加 46.875、0、953.125 ms，折合单逻辑核占用率约 0.22%、0%、4.56%。液态实例的 GPU 引擎计数器有 16 批应用 PID 样本，记录值均为 0%。另两种材质无该 PID 的引擎条目，DWM 活动未归因。这是当前机器上的短时观察。三实例均保持预期材质窗口、正常退出，数据库散列一致。采样未读取内存或显存计数器。见 `artifacts/review-20261128/nonmemory-idle-4b7e899933e34d54af15b0c97f2bdc48/result.json`。

- 在隔离原生宿主下放置自建静态背景窗口，确认液态 GPU 层启用后预热 5 秒。约 20 秒内捕获帧、GPU 绘制和背景映射更新增量均为 0，前后增强层保持启用，内部计时器均处于停止状态。宿主进程增加 31.25 ms CPU 时间。第一次运行的背景窗口在采样结束前触发了测试夹具自己的超时，延长夹具存活时间后重测通过。完整 Debug 桌面中的 CPU 差异仍待归因。见 `artifacts/review-20261128/functional-backdrop/gpu-static-frames.json`。

- 在独立编译的 Debug 诊断副本中沿用完整应用启动路径，用 10 秒预热后的两个快照读取现有计数。约 20 秒内，液态边缘捕获帧从 291 升至 891，GPU 绘制从 207 升至 637，背景映射更新保持 1 次，课表前景绘制保持 2 次，应用 CPU 时间增加 437.5 ms。液态层始终启用，捕获来源计数恒为 1。测试进程正常退出、数据库散列一致。见 `artifacts/review-20261128/nonmemory-idle-bbd520b732a3459ca42cfecbebb53b6d/result.json`。诊断仅存在于隔离副本。

- 在隔离 Debug 副本中用 Windows 26100 SDK 投影设置 `GraphicsCaptureSession.DirtyRegionMode = ReportOnly`。1149 个捕获帧均返回非空变化区域，约 20 秒的稳态窗口内仍有 599 个捕获帧和 433 次绘制。单凭此接口的空区域判断无法过滤当前会话的连续帧。见 `artifacts/review-20261128/nonmemory-idle-208a1a1b418b46a4ba8cbf42b87b64a7/LiquidEdge/dirty-regions.jsonl`。[Windows 捕获变化区域属性](https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscapturesession.dirtyregionmode?view=winrt-26100)

- 在隔离副本中每约 500 ms 对捕获源做一次临时 RGB 比较，只保存汇总计数，不保存图像或摘要值。74 对样本全部不同。1170×702 捕获区域中，98.04% 的比较像素发生 RGB 变化，76.53% 的比较像素至少有一个 RGB 通道变化超过 2，外侧 80 个像素的范围也有变化。只读枚举发现 Explorer 的可见 `Progman` 下挂着可见的 Wallpaper Engine `WPEDesktopDX11Window`。这些结果确认当前完整桌面观察期间背景在实际变化。系统静态壁纸下的完整程序对照仍待验收，比较诊断自身的 CPU 时间不用于产品性能判断。实例正常退出，数据库散列一致。见 `artifacts/review-20261128/nonmemory-idle-028b23794b7647d59c486ecf3268f76f/LiquidEdge/dirty-regions.jsonl` 和 `artifacts/review-20261128/wallpaper-source-topology.json`。
- 独立 WPF 背景窗口持续变色，产品原生窗口使用实际 WGC、D3D11 和 Composition。首次展开的 5.01 秒内收到 294 帧、绘制 110 次，重新展开的 5.01 秒内收到 296 帧、绘制 108 次，分别约 21.97 和 21.55 次绘制每秒。中间收起 3 秒，前后均确认毛玻璃和增强窗口消失、关系与订阅释放、计时器停止、捕获和绘制计数为 0。恢复后材质重新启用，夹具正常退出。采样证明本环境两段展开窗口的平均出帧在 30 FPS 目标内，实际拖动过程和逐帧间隔未纳入采样。见 `artifacts/review-20261128/functional-backdrop/gpu-cadence.json`。

- 在 150% 缩放下，以独立的产品原生宿主和当前 Explorer 壁纸验证实际拖动。仅对自建的移动态课表 HWND 临时提高层级，实时确认命中和原前台焦点后才发送按下。Windows 确认由课表取得鼠标捕获，实际移动 63×42 物理像素。保持按下期间，实时毛玻璃保留，液态层的 HWND、映射关系、订阅、计时器、捕获和绘制均已释放。松手后鼠标捕获解除，液态层在新课表矩形恢复并对齐，前台焦点保持。第一次使用普通自建背景时，桌面层排列未能建立采集源，未发送输入。切换到产品实际使用的 Explorer 背景后通过。见 `artifacts/review-20261128/functional-backdrop/gpu-drag-shell.log`。

### 完整桌面认证生命周期

- 四个独立 Debug 实例经设置入口启动真实 WebView2 控制器。分别从设置和登录窗口取消后，缓存散列一致，七个已观察到的 worker 与浏览器进程全部退出，刷新按钮重新启用，显式重试可再次启动 worker。主程序正常退出和只终止已核验的测试 PID 两种场景下，各有七个已观察到的进程，结束时均无残留。
- 每个场景使用新建数据目录、独立浏览器目录和本机回环代理，不转发外部请求，不读取日常认证会话与自启登记。脚本只向自建实例传递浏览器配置。四份报告在 `artifacts/review-20261128/functional-auth-desktop/`。真实学校账号、WebVPN 和线上刷新结果仍待验收。
- 会话删除另用新的虚构数据和浏览器目录复验。取消确认保留该目录的标记文件，且没有启动浏览器。启动真实 WebView2 后，确认删除回收已观察到的浏览器进程并清除本测试会话目录，课表数据库和设置文件的散列保持一致，刷新入口重新可用。16 项通过；脚本共用启动和导出逻辑的故障恢复模式也复测通过 21 项。两份报告位于 `artifacts/review-20261128/functional-profile-clear/`。回环代理不转发请求，日常认证目录和自启登记无需读取。

### 桌面宿主自动恢复

- 2026-12-02 在完整 Debug 实例中从已保存的悬浮球状态启动，实际注销该实例的 Shell 图标两次，均经定向 `TaskbarCreated` 恢复同一图标注册，悬浮球保持收起。随后对该实例发送托盘选择回调，恢复后的课表属于 Explorer `Progman`、保持固定穿透且无置顶样式，恢复原物理位置（90, 90）和 1170×702 尺寸，固定态保存成功。独立实例正常退出，图标注销，虚构数据库散列一致。第一次验证用窗口标题匹配桌面宿主时得到空句柄，改为读取实际所有者的窗口类和进程后通过。见 `artifacts/review-20261128/tray-restore-0261-833301076e0241c5b85536d49a90b4f4/result.json`。

- Windows 托盘退出使用虚构 40 门课的独立 Debug 实例。核对 `Shell_NotifyIconGetRect` 所给坐标和 Explorer 溢出区自动化边界，再实点右键打开菜单，按 PID 验证弹出菜单并点击“退出程序”。进程以 0 退出，Shell 不再返回该图标，数据库散列一致。另用测试 HWND 专属回调打开原生菜单并实点“设置”，用 X 关闭后进程仍运行，随后经菜单正常退出。连续两次实点打开菜单的初次尝试遇到溢出区位置变化，最终将物理退出和设置 X 拆开验收。见 `artifacts/review-20261128/functional-tray-exit-e2fec4ad60b34d23971361adce4a75c2/result.json` 和 `artifacts/review-20261128/functional-tray-exit-bdb9f7fdc989477fa2e5ab39c298606d/result.json`。

- 新增 `TaskbarCreated` 回归。先关闭测试宿主自己的课表 HWND，再把两次通知发给它的观察器，等待 Dispatcher 处理。宿主重建了课表，恢复 Explorer 的 `Progman` 归属和固定态穿透属性，保留几何、状态及材质偏好，表现恢复到与通知前相同的材质状态。过程中未触发应用命令，前台焦点未改变。材质绑定使用测试回调，窗口与消息路径使用真实 HWND。共 7 项恢复测试通过，见 `artifacts/review-20261128/tests/shell-recovery-final.trx`。实际重启 Explorer 和物理多屏仍待验收。
- 新增 `WM_DISPLAYCHANGE` 回归，给隔离宿主失效的显示器 ID 及超出工作区的课表位置。收到消息后，实际 HWND 回到主屏可用工作区，位置和 5:3 尺寸按该屏 DPI 换算，移动状态和前台焦点保持。当前系统只枚举一个显示器，物理连接和拔出仍待测试。包含两条新增恢复用例的 Windows 集成回归共 136 项通过。见 `artifacts/review-20261128/tests/nonmemory-windows-final.trx`。
- 通过 `validate-edge-interaction.ps1 -DesktopCoverOnly` 逐边验证普通前台窗口遮挡。确认鼠标命中属于非置顶前台窗口后，在边缘中心悬停约 1.3 秒，持续核对命中和前台焦点。四边均无打开事件和课表展开，四个隔离实例正常退出。12 项检查均通过，无遮挡分支另验。见 `artifacts/review-20261128/functional-desktop-cover/desktop-edge-cover.json`。
- 复核当前单屏四个边缘中心的系统命中，四点均属于前台 ChatGPT 窗口。自建普通窗口可用于遮挡测试，无法露出它下方的 Explorer 桌面边缘。见 `artifacts/review-20261128/desktop-edge-preflight.json`。
