# ClassIsland IPC Bridge Plugin

## 功能说明

本插件将 ClassIsland 的内部 IPC 事件桥接到 Windows 标准 IPC 机制，实现对外广播功能。

### 特性

- ✅ 监听 ClassIsland 内置事件（上课、课间、放学、时间状态变化）
- ✅ 通过 Windows 标准 IPC 广播事件数据
- ✅ 只向外广播，忽略所有传入连接
- ✅ 支持多种 Windows IPC 机制：
  - 内存映射文件 (Memory Mapped File)
  - 全局事件 (EventWaitHandle)
  - Windows 消息 (BroadcastSystemMessage)
- ✅ 自动重连机制
- ✅ 心跳保活

## 安装

1. 将编译好的插件放入 ClassIsland 的 `Plugins` 目录
2. 重启 ClassIsland

## 客户端接收示例

```csharp
// 接收广播的客户端示例
var receiver = new ClassIslandBroadcastReceiver();
receiver.BroadcastReceived += (s, data) => {
    Console.WriteLine($"[{data.Timestamp}] {data.EventName}");
};
receiver.Start();
```

## IPC 机制说明

### 内存映射文件
- 名称: `Global\ClassIsland_Broadcast_MMF`
- 大小: 1MB
- 格式: [4字节长度][JSON数据][4字节校验和]

### 全局事件
- 名称: `Global\ClassIsland_Broadcast_Event`
- 类型: AutoResetEvent

### Windows 消息
- 消息ID: 动态注册的 `ClassIsland_IPC_Broadcast`

## 广播事件类型

| EventType | 说明 |
|-----------|------|
| OnClass | 上课 |
| OnBreakingTime | 课间休息 |
| OnAfterSchool | 放学 |
| CurrentTimeStateChanged | 时间状态变化 |
| Heartbeat | 心跳 |
| ServerStarted | 服务器启动 |
| ServerStopped | 服务器停止 |

## 版本历史

### v1.0.0
- 初始版本
- 支持基础事件广播
```

## 编译和安装

```bash
# 编译插件
dotnet build -c Release

# 输出位置
# bin/Release/net8.0-windows/ClassIsland-IPCBridge.dll
```

## 插件特点

1. **完全符合 ClassIsland.PluginSdk 规范** - 使用正确的插件基类和生命周期
2. **正确使用 ClassIsland.Shared.Ipc** - 监听官方 IPC 事件
3. **只广播模式** - 服务器只向外发送数据，忽略传入连接
4. **多种广播机制** - 确保最大兼容性
5. **自动重连** - 连接断开时自动恢复
6. **低资源占用** - 使用异步和后台线程
7. **完善的日志** - 便于调试和监控