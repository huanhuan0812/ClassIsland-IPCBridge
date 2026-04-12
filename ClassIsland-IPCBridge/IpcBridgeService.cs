using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Shared.IPC;
using ClassIsland.Shared.IPC.Abstractions.Services;
using dotnetCampus.Ipc;
using dotnetCampus.Ipc.CompilerServices;
using dotnetCampus.Ipc.CompilerServices.GeneratedProxies;

namespace ClassIsland_IPCBridge;

/// <summary>
/// IPC桥接服务 - 连接ClassIsland IPC并转发事件到Windows广播
/// </summary>
public class IpcBridgeService
{
    private IpcClient? _ipcClient;
    private readonly WindowsBroadcastServer _broadcastServer;
    private readonly CancellationTokenSource _cts = new();
    private bool _isConnected = false;
    private int _reconnectCount = 0;
    private Timer? _reconnectTimer;
    private Timer? _keepAliveTimer;
    private Timer? _statePollingTimer;

    public IpcBridgeService(WindowsBroadcastServer broadcastServer)
    {
        _broadcastServer = broadcastServer;
    }

    public void Start()
    {
        Console.WriteLine("[IPC Bridge] 正在启动IPC桥接服务...");
        
        _ = Task.Run(ConnectAndListen);
        _reconnectTimer = new Timer(ReconnectCallback, null, 30000, 30000);
        _keepAliveTimer = new Timer(KeepAliveCallback, null, 10000, 10000);
        _statePollingTimer = new Timer(StatePollingCallback, null, 5000, 5000);
    }
    
    private void ReconnectCallback(object? state)
    {
        if (!_isConnected && !_cts.IsCancellationRequested)
        {
            Console.WriteLine("[IPC Bridge] 尝试重新连接ClassIsland IPC...");
            _ = Task.Run(ConnectAndListen);
        }
    }
    
    private void KeepAliveCallback(object? state)
    {
        if (_isConnected && _ipcClient?.PeerProxy != null)
        {
            var heartbeatData = new BroadcastData
            {
                EventType = "IPCHeartbeat",
                EventName = "IPC心跳",
                Timestamp = DateTime.Now,
                EventData = new { IsConnected = true, Timestamp = DateTime.Now.Ticks }
            };
            _broadcastServer.Broadcast(heartbeatData);
        }
    }
    
    private void StatePollingCallback(object? state)
    {
        if (_isConnected && _ipcClient?.PeerProxy != null)
        {
            _ = Task.Run(() => BroadcastCurrentLessonInfo());
        }
    }
    
    private async Task ConnectAndListen()
    {
        try
        {
            await ConnectToClassIsland();
            
            while (_isConnected && !_cts.IsCancellationRequested)
            {
                await Task.Delay(1000, _cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[IPC Bridge] 连接任务已取消");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 连接ClassIsland IPC失败: {ex.Message}");
            _isConnected = false;
        }
    }
    
    private async Task ConnectToClassIsland()
    {
        try
        {
            Console.WriteLine($"[IPC Bridge] 正在连接到ClassIsland IPC... (尝试 #{++_reconnectCount})");
            
            _ipcClient = new IpcClient();
            
            RegisterEventHandlers();
            
            await _ipcClient.Connect();
            _isConnected = true;
            _reconnectCount = 0;
            
            Console.WriteLine("[IPC Bridge] 已成功连接到ClassIsland IPC");
            
            BroadcastFullState();
        }
        catch (Exception ex)
        {
            _isConnected = false;
            Console.WriteLine($"[警告] 连接ClassIsland IPC失败: {ex.Message}");
            throw;
        }
    }
    
    private void RegisterEventHandlers()
    {
        if (_ipcClient == null) return;
        
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.OnClassNotifyId, 
            OnClassEvent);
        
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.OnBreakingTimeNotifyId, 
            OnBreakingTimeEvent);
        
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.OnAfterSchoolNotifyId, 
            OnAfterSchoolEvent);
        
        _ipcClient.JsonIpcProvider.AddNotifyHandler(
            IpcRoutedNotifyIds.CurrentTimeStateChangedNotifyId, 
            OnTimeStateChangedEvent);
        
        Console.WriteLine("[IPC Bridge] IPC事件处理器已注册");
    }
    
    private void BroadcastFullState()
    {
        try
        {
            if (_ipcClient == null || !_isConnected || _ipcClient.PeerProxy == null) return;
            
            var lessonService = _ipcClient.Provider.CreateIpcProxy<IPublicLessonsService>(_ipcClient.PeerProxy);
            var profileService = _ipcClient.Provider.CreateIpcProxy<IPublicProfileService>(_ipcClient.PeerProxy);
            
            var fullStateData = new FullStateBroadcastData
            {
                EventType = "FullState",
                EventName = "完整状态",
                Timestamp = DateTime.Now,
                
                IsTimerRunning = lessonService.IsTimerRunning,
                CurrentState = lessonService.CurrentState.ToString(),
                CurrentSubjectName = lessonService.CurrentSubject?.Name ?? "无",
                CurrentTimeStart = lessonService.CurrentTimeLayoutItem?.StartTime.ToString() ?? "未知",
                CurrentTimeEnd = lessonService.CurrentTimeLayoutItem?.EndTime.ToString() ?? "未知",
                CurrentSelectedIndex = lessonService.CurrentSelectedIndex,
                IsClassPlanEnabled = lessonService.IsClassPlanEnabled,
                IsClassPlanLoaded = lessonService.IsClassPlanLoaded,
                IsLessonConfirmed = lessonService.IsLessonConfirmed,
                
                OnClassLeftSeconds = (int)lessonService.OnClassLeftTime.TotalSeconds,
                OnBreakingLeftSeconds = (int)lessonService.OnBreakingTimeLeftTime.TotalSeconds,
                
                NextClassSubjectName = lessonService.NextClassSubject?.Name ?? "无",
                NextClassTimeStart = lessonService.NextClassTimeLayoutItem?.StartTime.ToString() ?? "未知",
                NextClassTimeEnd = lessonService.NextClassTimeLayoutItem?.EndTime.ToString() ?? "未知",
                NextBreakingTimeStart = lessonService.NextBreakingTimeLayoutItem?.StartTime.ToString() ?? "未知",
                NextBreakingTimeEnd = lessonService.NextBreakingTimeLayoutItem?.EndTime.ToString() ?? "未知",
                
                CurrentClassPlanName = lessonService.CurrentClassPlan?.Name ?? "无课表",
                IsCurrentProfileTrusted = profileService.IsCurrentProfileTrusted,
                CurrentProfilePath = profileService.CurrentProfilePath
            };
            
            _broadcastServer.Broadcast(fullStateData);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 获取完整状态失败: {ex.Message}");
        }
    }
    
    private void BroadcastCurrentLessonInfo()
    {
        try
        {
            if (_ipcClient == null || !_isConnected || _ipcClient.PeerProxy == null) return;
            
            var lessonService = _ipcClient.Provider.CreateIpcProxy<IPublicLessonsService>(_ipcClient.PeerProxy);
            
            var currentSubject = lessonService.CurrentSubject;
            var currentTimeItem = lessonService.CurrentTimeLayoutItem;
            
            var lessonData = new LessonInfoBroadcastData
            {
                EventType = "LessonInfo",
                EventName = "课程信息更新",
                Timestamp = DateTime.Now,
                CurrentSubjectName = currentSubject?.Name ?? "无课程",
                CurrentTimeStart = currentTimeItem?.StartTime.ToString() ?? "未知",
                CurrentTimeEnd = currentTimeItem?.EndTime.ToString() ?? "未知",
                ClassPlanName = lessonService.CurrentClassPlan?.Name ?? "无课表",
                CurrentState = lessonService.CurrentState.ToString(),
                IsTimerRunning = lessonService.IsTimerRunning,
                OnClassLeftSeconds = (int)lessonService.OnClassLeftTime.TotalSeconds,
                OnBreakingLeftSeconds = (int)lessonService.OnBreakingTimeLeftTime.TotalSeconds,
                NextClassSubjectName = lessonService.NextClassSubject?.Name ?? "无",
                NextClassTime = lessonService.NextClassTimeLayoutItem?.StartTime.ToString() ?? "未知"
            };
            
            _broadcastServer.Broadcast(lessonData);
            
            var sb = new StringBuilder();
            sb.AppendLine($"当前科目： {lessonService.CurrentSubject?.Name}");
            sb.AppendLine($"当前状态： {lessonService.CurrentState}");
            sb.AppendLine($"当前时间点： {lessonService.CurrentTimeLayoutItem?.StartTime} - {lessonService.CurrentTimeLayoutItem?.EndTime}");
            Console.WriteLine($"[IPC Bridge] 课程信息: {sb}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 获取当前课程信息失败: {ex.Message}");
        }
    }

    private void OnClassEvent()
    {
        Console.WriteLine("[IPC Bridge] [上课事件] 收到上课通知");
        
        var broadcastData = new BroadcastData
        {
            EventType = IpcRoutedNotifyIds.OnClassNotifyId,
            EventName = "上课",
            Timestamp = DateTime.Now,
            EventData = new { Message = "上课时间到", Type = "class_start" }
        };
        
        _broadcastServer.Broadcast(broadcastData);
        _ = Task.Run(BroadcastFullState);
    }

    private void OnBreakingTimeEvent()
    {
        Console.WriteLine("[IPC Bridge] [课间事件] 收到课间休息通知");
        
        var broadcastData = new BroadcastData
        {
            EventType = IpcRoutedNotifyIds.OnBreakingTimeNotifyId,
            EventName = "课间休息",
            Timestamp = DateTime.Now,
            EventData = new { Message = "课间休息时间", Type = "break_start" }
        };
        
        _broadcastServer.Broadcast(broadcastData);
        _ = Task.Run(BroadcastCurrentLessonInfo);
    }

    private void OnAfterSchoolEvent()
    {
        Console.WriteLine("[IPC Bridge] [放学事件] 收到放学通知");
        
        var broadcastData = new BroadcastData
        {
            EventType = IpcRoutedNotifyIds.OnAfterSchoolNotifyId,
            EventName = "放学",
            Timestamp = DateTime.Now,
            EventData = new { Message = "放学时间到", Type = "school_end" }
        };
        
        _broadcastServer.Broadcast(broadcastData);
    }

    private void OnTimeStateChangedEvent()
    {
        Console.WriteLine("[IPC Bridge] [时间状态变化] 收到时间状态变化通知");
        
        var stateData = new BroadcastData
        {
            EventType = IpcRoutedNotifyIds.CurrentTimeStateChangedNotifyId,
            EventName = "时间状态变化",
            Timestamp = DateTime.Now,
            EventData = new { Message = "当前时间点状态已变化" }
        };
        _broadcastServer.Broadcast(stateData);
        
        BroadcastFullState();
    }
    
    public void Stop()
    {
        _cts.Cancel();
        _reconnectTimer?.Dispose();
        _keepAliveTimer?.Dispose();
        _statePollingTimer?.Dispose();
        _isConnected = false;
        
        Console.WriteLine("[IPC Bridge] IPC桥接服务已停止");
    }
}