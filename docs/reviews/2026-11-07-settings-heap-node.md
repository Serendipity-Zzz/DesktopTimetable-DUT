# 设置堆调查与图标共享节点

日期：2026-11-07，Asia/Shanghai。用户要求暂停，保留本地未提交修改。

## 已完成

检查设置页事件订阅及预览计时器的关闭路径。新增独立测量参数 `-CaptureHeapDump`，仅对脚本创建、核对 PID/启动时间/路径的虚构数据进程，在资源采样结束后抓取 Heap 快照。没有强制 GC 或裁剪工作集。

两次运行均为 ClearFrosted、30 次设置开关、60 秒基线和 60 秒回稳，随后 2 秒收尾采样及堆快照；该短采样不等于正式预算验收。

| 观察 | 修改前 | 图标共享后 |
| --- | ---: | ---: |
| 基线 Private Bytes / 工作集 | 58.46 / 132.39 MiB | 73.65 / 148.43 MiB |
| 回稳 Private Bytes / 工作集 | 91.77 / 178.50 MiB | 87.47 / 172.14 MiB |
| 堆中 IconBitmapDecoder 数量 | 7 | 1 |
| 堆中 SettingsWindow 数量 | 7 | 10 |
| GC 提交堆 | 21,311,488 bytes | 25,247,744 bytes |

修改前 7 个窗口逐一 gcroot：6 个无根，1 个通过 UI Automation ElementProxy/TabItemAutomationPeer 引用。修改后的窗口也检查了引用路径，仍见辅助功能代理引用。未发现本次快照中的会话事件订阅保留；不能凭一次快照断言没有其它泄漏，不能把所有待回收窗口当作泄漏。

WindowFrame 现在进程内惰性解码一次图标并冻结全部尺寸帧，供各 UI dispatcher 复用。测试验证跨 dispatcher、关闭窗口后读取像素及图标文件未被占用；1 项通过。Desktop Debug 构建零警告、零错误，diff 检查通过。

## 证据

- 修改前：`artifacts/review-resource-166f5c25f58443fb8f6eae0de8b4a3b8/`。
- 修改后：`artifacts/review-resource-bca5823096844238895e23dd8d77d2b2/`。
- 各目录保留 report.json、settings-heap.dmp、heap-summary.txt、window-roots.txt；只含独立测试进程的数据。
- 定向测试：`artifacts/review-20261107/tests/shared-icon.trx`。
- 两个测试程序正常退出，数据库、自启登记、冻结运行文件未变，设置循环期间 settings.json 未重写。暂停时已再次核对原 PID/启动时间对应进程不再运行。

## 未完成与恢复起点

图标解码器数量减少已有直接证据，但两轮基线不同，不将内存下降全部归因于图标共享。工作集仍高于默认 150 MiB 警戒线，资源收敛未通过。

恢复后继续调查原生图像、字体及框架映射的驻留占用；再补真实浏览器循环、液态/GPU、四态及完整 24 小时观察。没有新的长测留在后台。未操作日常目录或进程，未 release、commit、push 或打标签。
