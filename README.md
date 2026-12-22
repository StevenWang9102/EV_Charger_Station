# EV Charger Station

需要 .NET 9 SDK。打开 PowerShell，在仓库内运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\Start-Demo.ps1
```

打开 http://localhost:5080。Ctrl+C 停止三个进程。手机和电脑连同一网络时，加 -Lan 启动参数并打开脚本显示的地址。Windows 防火墙需要允许 TCP 5080。手机通过普通局域网 HTTP 可以看状态和演示位置，真实定位需要受信任的 HTTPS。电脑使用 localhost 可以授权定位。

## 结构

| 组件 | 职责 |
|---|---|
| Fleet.Simulator | 独立设备模拟进程，启动时发一轮心跳，此后每 30 秒发送 |
| Fleet.Api | 设备心跳、充电桩目录及可用性、充电会话 |
| Fleet.Web | Blazor 网页。服务器端通过 FleetClient 访问 API，手机端不直接访问设备接口 |

API 的 Fleet 集中维护会话和设备状态。设备状态和会话在同一把锁内更新，两个并发启动请求最多一个成功。TimeProvider 由依赖注入提供。未来切换数据库时，应维持这个原子约束。当前只部署一个 API 实例，状态存于内存。

## HTTP JSON v1

- POST /device/v1/{id}/heartbeat，JSON 如 {"condition":"Ready"}，也接受 Faulted。有效返回 204，未知设备返回 404，无效状态返回 400。服务器记录收到时间。未收到心跳或 75 秒未更新时显示 Offline。
- GET /api/v1/chargers，返回位置、功率、最后心跳、状态和活动会话。
- POST /api/v1/chargers/{id}/sessions，仅 Available 可启动，返回会话 ID，其他情况返回 409。
- DELETE /api/v1/chargers/{id}/sessions/{session}，结束指定会话。

页面每 5 秒更新。状态优先级为 Offline、Faulted、Charging、Available。离线或故障不会自动清除活动会话。模拟数据在旧金山，按到用户或演示位置的直线距离排序。

## 项目节奏

1. 当前演示版覆盖找桩、心跳和会话闭环。四个预置桩展示 Available、Faulted 和 Offline，启动模拟会话可看到 Charging。
2. 接入持久化，补充设备注册、停用、站点维护、用户身份与会话归属，按模块增加测试。
3. 接入真实设备时，引入每设备身份、TLS、重放防护、命令确认和可观测性。之后可把本地协议适配到现场采用的协议。
4. 多 API 副本共享持久化状态，再逐步引入消息队列、推送、部署与监控。

当前会话只是模拟，未接真实充电、计量或支付。演示模式使用无鉴权接口，仅用于本机或可信局域网。
