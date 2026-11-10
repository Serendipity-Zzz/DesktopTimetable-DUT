# AuthWorker 协议 v4

主程序启动参数仍只有随机 pipe 名与 64 位十六进制 nonce；Named Pipe 限当前用户，并核对实际连接子进程 PID。所有 JSON 帧使用 4 字节小端长度、UTF-8、5 MiB 上限、严格未知字段拒绝和有界深度。

WorkerRequest 包含 protocolVersion=4、requestId、generation、nonce、taskKind、allowedHosts、deadlineUtc，以及可空 profileScopeId。generation 是 AccountGeneration 对象。profileScopeId 只能为 64 个十六进制字符，不是可执行路径、任意文件名、URL 或凭据。

默认运行目录对应 null scope，继续使用既有 `%LOCALAPPDATA%/DLUTDesktopTimetable/auth-profile`。显式独立数据目录以规范绝对路径大写字符串的 SHA-256 生成 scope，worker 在固定应用目录下解析为 `profiles/<scope>/auth-profile`。工作目录原文不进入 worker 参数或管道，不复制默认会话；不同数据目录不共用登录资料。

worker 诊断日志也使用同一 scope 的 `logs/auth-worker.log`。收到并校验请求前仅在内存保留最近 16 条固定阶段事件；绑定 requestId 和 scope 后写入对应日志，并保留原事件时间。握手失败且未绑定时不写磁盘，由父进程观察退出/管道失败。默认 null scope 的合法请求保留原日志位置；日志不包含 nonce、URL 或异常正文。此行为不改变协议字段和版本。

scope 字段在 v2 引入。v3 在 WorkerDiagnostics 增加可空 retryAfterUtc：取消/关闭同样返回学校限流截止时间，主程序持久化设置并限制下一次手动刷新。不能因关闭窗口而绕过该期限；期满只恢复准入，不自动抓取。主程序与随包 worker 必须匹配，不静默兼容旧进程。数据库 user_version=2、标准课表 schemaVersion=1.0、脱敏 ObservationReport version=1 是独立版本，不随 IPC 一同变更。

当前 v4 增加 processes 和 processTrackingTruncated。最多记录 128 个进程的 PID、固定角色、首次/最后观察毫秒数及确认退出毫秒数；时间相对于 worker 打开时的单调时钟，不是 OS 创建时间。存在 processes 时，其 PID 集合必须与 processIds 一致；BrowserExited=true 必须为这些记录提供退出观察时间。角色列表消失不能视为退出；实际回收仍限定在父程序拥有的 Job。超限标记截断，不提供结束任意 PID 的权限，不记录命令行、URL、profile 路径或凭据。

取消控制仍使用相同 requestId、generation、nonce。完成结果在主程序核对当前 generation；清会话先增加 generation，取消并等待自有 worker/browser 退出，再获取相同 profile mutex 清理目录。迟到旧结果不能覆盖当前操作或课表。

当前 ReadTimetable 仍返回 UnsupportedSchema；本期只从用户触发的 InteractiveLogin 进入学校页面并读取本人课表。成功在内存标准化后返回 Completed/datasetJson，主程序校验并事务提交；其他状态不得携带 dataset。原始学校响应与凭据不进入业务数据库；纯读取/映射文件由 worker 编译链接复用，worker 不引用 SQLite 或写业务数据库。实际联调见 [本人导入](../validation/real-school-import-stage.md)，v3 的限流及恢复验证见 [刷新反馈](../validation/school-refresh-feedback-stage.md)。旧 v1/v2 生命周期报告保留历史版本语义。
