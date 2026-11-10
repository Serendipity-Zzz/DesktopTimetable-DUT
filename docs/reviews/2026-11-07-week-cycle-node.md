# 周切换与边界去重节点

日期：2026-11-07，Asia/Shanghai。遵守本地 Debug、独立虚构数据、日常目录及进程不操作的约束。

## 改动与行为验证

- SetWeek 对限制到当前周的请求不重新生成周投影、不发布 WeekChanged，避免首末周越界点击触发设置写盘。仍刷新今日状态，并保留分页复位。
- 周视图提供 UI Automation RangeValue 接口，可读取和选择整数教学周；锁定态、无数据及禁用控件拒绝修改，越界/小数/非有限值拒绝。显示名称和状态继续沿用原有自动化信息。
- 独立测量脚本增加 WeekChanges 参数，先通过自有窗口按钮进入可移动状态，再使用上述接口交替选择第 1、2 周，每次核对持久化周次。无需移动全局鼠标。
- Desktop Debug 构建零警告、零错误；ProjectionViewTests 5 项通过，覆盖边界重复选择、课程开始状态更新、辅助功能约束及原有投影行为。结果：`artifacts/review-20261107/tests/week-accessibility.trx`。

## 50 次循环观测

命令：

```powershell
pwsh -NoProfile -File scripts/measure-review-build.ps1 -WeekChanges 50 -WarmupSeconds 0 -SampleSeconds 60 -IntervalSeconds 5
```

原始报告：`artifacts/review-resource-7483a33c87474808bb0a47f41ea7ac3e/report.json`。独立冻结 Debug 副本、40 门虚构课程、ClearFrosted。预先切换两个方向，再采样 60 秒基线；50 次实际周变更后回稳 60 秒，随后再采样 60 秒。

| 指标 | 基线最后样本 | 回稳最后样本 |
| --- | ---: | ---: |
| Private Bytes | 54.0 MiB | 67.6 MiB |
| 工作集 | 123.7 MiB | 140.6 MiB |
| 句柄 | 717 | 713 |
| 线程 | 22 | 20 |
| GDI / USER | 68 / 59 | 68 / 58 |

后续一分钟 P95 Private Bytes 67.75 MiB、工作集约 140.8 MiB，13 个样本，无读取失败；GPU 无可归因样本，不能记为零。进程正常退出，数据库、自启登记、冻结程序散列均不变。

这证明 50 次实际周切换完成，句柄及 GDI/USER 端点未增长；内存端点仍有增加，不能宣称长期资源收敛。此处没有规定的 5+10 分钟稳态、Release 硬件矩阵或 24 小时跨度，正式资源验收仍开放。设置循环约 170 MiB 的警戒项也未解除。

早期脚本尝试保留于 `review-resource-873eb390d43349cbbb0c1959b9ccb16c`（锁定态不接受周切换）、`review-resource-f7552d5cadd44697b14ebabfe4465d04`（原生消息未驱动 WPF 周选择），均正常退出、未计入完成次数；最终改用标准辅助功能路径。

下一步继续调查设置循环内存增长与视图资源所有权，再补浏览器、液态/GPU、四态及完整 24 小时观察。本节点未 release、commit、push 或打标签。
