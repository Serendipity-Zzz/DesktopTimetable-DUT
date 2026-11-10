# worker 测试与诊断隔离节点

日期：2026-11-07，Asia/Shanghai。用户恢复任务后完成的本地 Debug 节点。

## 改动

- WorkerTrace 在合法请求绑定前只保留最多 16 条内存阶段事件，绑定后写入该 scope 的日志目录。保留原事件时间，并统一附上请求关联 ID；非法 scope 和重复绑定被拒绝。日志写入和轮转在进程内串行。
- Program 在 WorkerWire.Validate 后传入请求 scope。默认合法请求继续使用既有默认目录，独立数据目录不再写默认 worker 日志；协议版本不变。
- AuthWorkerTests 根据测试程序集构建配置定位程序，每次调用使用新 scope；直接启动拒绝测试指定当前 .NET 运行时并禁用运行时安装对话框。
- 新增有界预绑定事件、非法绑定、重复绑定及 10 次非交互 worker 正常退出检查。每次日志只含对应关联 ID，不创建浏览器 profile。

## 集中验证

- Desktop Debug 构建（含 AuthWorker 及部署复制）：零警告、零错误。
- `AuthWorkerTests` 排除 `InteractiveBrowser`：8 项通过、0 失败。
- 原始结果：`artifacts/review-20261107/tests/worker-isolation.trx`。
- `git diff --check` 通过（仅现有换行符转换提示）。

测试只使用新生成 scope，未进入学校登录页面、读取日常账号或改动自启登记。日常 release 目录及其进程未操作；未制作 release、commit、push 或标签。

## 验收边界与续接

10 次循环使用 ReadTimetable 的 UnsupportedSchema 路径，只证明 worker 管道、日志隔离和退出；不等价于 10 次 WebView2 浏览器开关或资源回稳验收。未运行交互浏览器测试、未重启 24 小时观察。

下一节点：验证设置保存失败后的再次操作重试，再继续定位设置循环工作集增长；后续补齐周切换、浏览器、液态/GPU 和完整 24 小时观察。此前约 170 MiB 设置循环工作集警戒项继续保留。
