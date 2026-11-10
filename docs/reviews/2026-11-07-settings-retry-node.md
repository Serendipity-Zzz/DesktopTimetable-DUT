# 设置保存失败重试节点

日期：2026-11-07，Asia/Shanghai。仅本地 Debug 修改和独立虚构数据验证。

## 发现与修复

原先 settingsWriteFailed 只在稳定布局事件中允许重试。然而设置弹窗开关发出的是非稳定事件，锁定态下关闭窗口后不会到达重试分支。真实文件锁故障注入复现了该问题。

DesktopSession.UpdatePopupState 现在在此前保存失败、上一次保存已完成且未退出时尝试保存当前设置。保留稳定布局去重逻辑；没有增加定时重试或正常弹窗开关写盘。

## 验证入口

`scripts/measure-review-build.ps1` 新增 `-VerifySettingsRetry`。仅在脚本新建的虚构数据目录中，以 FileShare.Read 打开 settings.json，允许读取但阻止原子替换。通过自有进程窗口的 UI Automation 修改“减少动画”，等待 SettingsWriteFailed，核对原文件，再释放锁、关闭设置触发重试。

命令：

```powershell
pwsh -NoProfile -File scripts/measure-review-build.ps1 -Material Solid -WarmupSeconds 0 -SampleSeconds 2 -IntervalSeconds 1 -VerifySettingsRetry
```

Debug Desktop（含依赖）构建零警告、零错误。成功报告：`artifacts/review-resource-23f066f4aa2d44539a46f8d3df6f11cb/report.json`。

- 故障被记录，受阻期间原设置字节未变。
- 解除锁后仅关闭弹窗，修改值成功持久化，其它设置字段不变。
- 再次开关弹窗不重写设置，临时文件已清理。
- 自有测试进程正常退出；数据库、自启登记及冻结 Debug 程序散列不变。

失败证据保留：`review-resource-dbba48534cfe4f06b29a78535fb70039` 为修复前未重试；`review-resource-dfe437542e2747a093221b941525951a` 为观察端读取与原子替换相遇的共享访问失败，后改为允许替换的短暂读取并容忍暂时 IOException。两次均正常退出，没有重写原报告为通过。

这次 2 秒采样仅为行为验证收尾，不代表资源预算验收。设置循环工作集警戒、50 次周切换、真实浏览器循环、液态/GPU 以及完整 24 小时观察仍未完成。未操作日常目录或进程，未 release、commit、push 或打标签。
