using System;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared.IPC;
using ClassIsland.Shared.IPC.Protobuf.Client;
using Microsoft.Extensions.Logging;

namespace ClassIsland_IPCBridge;

/// <summary>
/// IPC广播服务 - 连接ClassIsland IPC并转发事件到Windows广播
/// </summary>
public class IpcBroadcastService : IDisposable
{
    private IpcClient? _ipcClient;
    private readonly WindowsBroadcastServer _broadcastServer;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts = new();
    private bool _isConnected = false;
    private bool _disposed = false;
    private int _reconnectCount = 0;

    public IpcBroadcastService(WindowsBroadcastServer broadcastServer, ILogger logger)
    {
        _broadcastServer = broadcastServer;
        _logger = logger;
    }

    /// <summary>
    /// 启动IPC监听
    /// </summary>
    public async Task StartListeningAsync()
    {
        _logger.LogInformation("正在启动IPC监听服务...");
        
        // 启动重连循环
        _ = Task.Run(ReconnectLoop);
    }
    
    /// <summary>
    /// 重连循环
    /// </summary>
    private async Task ReconnectLoop()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            try
            {
                if (!_isConnected)
                {
                    await ConnectToClassIsland();
                }
                
                await Task.Delay(5000, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "重连循环异常");
                await Task.Delay(10000, _cts.Token);
            }
        }
    }
    
    /// <summary>
    /// 连接到ClassIsland
    /// </summary>
    private async Task ConnectToClassIsland()
    {
        try
        {
            _logger.LogInformation($"正在连接到ClassIsland IPC... (尝试 #{++_reconnectCount})");
            
            _ipcClient?.Dispose();
            _ipcClient = new IpcClient();
            
            // 在连接之前注册事件处理器
            RegisterEventHandlers();
            
            // 连接到ClassIsland
            await _ipcClient.Connect();
            _isConnected = true;
            _reconnectCount = 0;
            
            _logger.LogInformation("已成功连接到ClassIsland IPC");
            
            // 连接成功后立即获取并广播当前状态
            await BroadcastCurrentState();
        }
        catch (Exception ex)
        {
            _isConnected = false;
            _logger.LogWarning($"连接ClassIsland IPC失败: {ex.Message}");
        }
    }
    
    /// <summary>
    /// 注册所有事件处理器
    /// </summary>
    private void RegisterEventHandlers()
    {
        if (_ipcClient == null) return;
        
        // 上课事件
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.OnClassNotifyId, 
            OnClassEvent);
        
        // 课间休息事件
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.OnBreakingTimeNotifyId, 
            OnBreakingTimeEvent);
        
        // 放学事件
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.OnAfterSchoolNotifyId, 
            OnAfterSchoolEvent);
        
        // 当前时间点状态变化事件
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.CurrentTimeStateChangedNotifyId, 
            OnTimeStateChangedEvent);
        
        _logger.LogInformation("IPC事件处理器已注册");
    }
    
    /// <summary>
    /// 广播当前状态
    /// </summary>
    private async Task BroadcastCurrentState()
    {
        try
        {
            if (_ipcClient == null || !_isConnected) return;
            
            // 获取课程服务
            var lessonsService = _ipcClient.Provider.CreateIpcProxy<IPublicLessonsService>(_ipcClient.PeerProxy);
            
            var stateData = new LessonStateBroadcastData
            {
                EventType = "CurrentState",
                EventName = "当前状态",
                Timestamp = DateTime.Now,
                CurrentLessonName = "未知",
                CurrentSubject = "未知"
            };
            
            _broadcastServer.Broadcast(stateData);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取当前状态失败");
        }
    }

    /// <summary>
    /// 上课事件处理
    /// </summary>
    private void OnClassEvent()
    {
        _logger.LogInformation("[上课事件] 收到上课通知");
        
        var broadcastData = new BroadcastData
        {
            EventType = "OnClass",
            EventName = "上课",
            Timestamp = DateTime.Now,
            EventData = new { 
                Message = "上课时间到",
                Type = "class_start"
            }
        };
        
        _broadcastServer.Broadcast(broadcastData);
    }

    /// <summary>
    /// 课间休息事件处理
    /// </summary>
    private void OnBreakingTimeEvent()
    {
        _logger.LogInformation("[课间事件] 收到课间休息通知");
        
        var broadcastData = new BroadcastData
        {
            EventType = "OnBreakingTime",
            EventName = "课间休息",
            Timestamp = DateTime.Now,
            EventData = new { 
                Message = "课间休息时间",
                Type = "break_start"
            }
        };
        
        _broadcastServer.Broadcast(broadcastData);
    }

    /// <summary>
    /// 放学事件处理
    /// </summary>
    private void OnAfterSchoolEvent()
    {
        _logger.LogInformation("[放学事件] 收到放学通知");
        
        var broadcastData = new BroadcastData
        {
            EventType = "OnAfterSchool",
            EventName = "放学",
            Timestamp = DateTime.Now,
            EventData = new { 
                Message = "放学时间到",
                Type = "school_end"
            }
        };
        
        _broadcastServer.Broadcast(broadcastData);
    }

    /// <summary>
    /// 时间状态变化事件处理
    /// </summary>
    private async void OnTimeStateChangedEvent()
    {
        _logger.LogDebug("[时间状态变化] 收到时间状态变化通知");
        
        try
        {
            await BroadcastCurrentState();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "处理时间状态变化事件失败");
        }
    }
    
    /// <summary>
    /// 停止服务
    /// </summary>
    public void Stop()
    {
        _cts.Cancel();
        _isConnected = false;
        _logger.LogInformation("IPC监听服务已停止");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        _cts.Cancel();
        _cts.Dispose();
        _ipcClient?.Dispose();
    }
}