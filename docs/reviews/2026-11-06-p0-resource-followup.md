# P0 资源与节电续接审核记录

日期：2026-11-06，Asia/Shanghai。状态：本地未提交、未打包，等待用户审核。

## 改动与需求

**PRD F17 / G3。** 原材质控制器处理高对比和关闭透明效果，但没有接入系统节电状态。新增 `NativePowerSaving`，在启动时读取快照，通过宿主已有消息窗口接收电源通知，退出时注销。重复、未知 GUID、错误长度或未知值不改变状态；查询失败保留已知状态。恢复/电源状态消息会重新查询，没有常驻轮询。用电池供电本身不等同于开启节电。

材质在节电开启时使用现有释放链路停止待生成工作并释放玻璃/边缘资源，保留深浅配色与用户参数；关闭节电后由原窗口状态决定恢复显示。测试验证收起状态不会被电源消息展开。不会写入 settings 或触发学校同步。

接口依据：[SYSTEM_POWER_STATUS](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-system_power_status)、[RegisterPowerSettingNotification](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerpowersettingnotification)、[POWERBROADCAST_SETTING](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-powerbroadcast_setting)。采用 `GUID_POWER_SAVING_STATUS`，不依赖文档仍标为预发布的扩展节能接口。

**PRD F05 / F19。** 原 `Today()` 每分钟重建整周记录并进行整周冲突比较，再取今日课程。现在先按上海日期筛选，再为当天生成记录、排序和检查冲突；`Week()` 仍生成完整的显示周。扫描源记录仍然存在，当天课程冲突算法未改变；不宣称消除了全部投影成本。

## 验证结果

| 检查 | 结果 | 证据 |
|---|---|---|
| Domain 全部测试 | 55 通过，0 失败，0 跳过 | `artifacts/review-20261106/tests/p0-followup-domain.trx` |
| Windows 定向测试 | 46 通过，0 失败，0 跳过 | `artifacts/review-20261106/tests/p0-followup-windows.trx` |
| 整个解决方案 Debug 构建 | 0 警告，0 错误 | 本轮 `dotnet build DlutTimetable.slnx -c Debug` 输出 |

Windows 范围：PowerSavingTests、MaterialTests、ProjectionViewTests、RecoveryTests。新增用例覆盖电源快照/恢复、未知通知、重复通知、原生宿主分发/注销、收起状态、深浅色实色像素、待解码工作取消与偏好恢复。宿主电源通知只发送给测试自己的 HWND；没有切换系统节电设置或操作日常窗口。

投影新增用例覆盖同日冲突、下一节、跨日、明确日期在校历调整后的归属，以及增加 600 条其他日期课程时今日分配不随之增长的约束。该约束使用当前线程的托管分配读数，允许每次 4 KiB 差额；不是整个应用工作集、GPU 或长期资源预算的验收。

复现命令（仓库根目录，本机固定 SDK 10.0.402）：

```powershell
./.tools/dotnet/dotnet.exe test tests/Domain.Tests/Domain.Tests.csproj -c Debug --logger 'trx;LogFileName=p0-followup-domain.trx' --results-directory artifacts/review-20261106/tests
./.tools/dotnet/dotnet.exe test tests/Windows.IntegrationTests/Windows.IntegrationTests.csproj -c Debug --filter 'FullyQualifiedName~PowerSavingTests|FullyQualifiedName~MaterialTests|FullyQualifiedName~ProjectionViewTests|FullyQualifiedName~RecoveryTests' --logger 'trx;LogFileName=p0-followup-windows.trx' --results-directory artifacts/review-20261106/tests
./.tools/dotnet/dotnet.exe build DlutTimetable.slnx -c Debug
```

NuGet 的普通本地 restore 会将历史发布锁文件中的项目版本/RID 条目改写为本地构建形式。本轮已只撤回这些自动生成的锁文件变化，包版本及依赖清单未修改。

## 验收边界

未实测真实系统节电切换时的 GPU 驱动行为，未进行稳态资源复测或 24 小时观察，不将历史资源警戒项标为通过。P1/P2 未在本轮扩展。

用户指定的日常目录、日常进程及其数据不作为测试目标。没有运行发布、安装、更新本人会话或清理脚本；没有创建 release、标签、commit 或 push。日常版本仍是原先的 0.26.0-dev，本轮改动尚未应用到它。
