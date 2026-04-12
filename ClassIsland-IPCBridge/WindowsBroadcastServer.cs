using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ClassIsland_IPCBridge;

/// <summary>
/// Windows标准IPC广播服务器
/// 使用多种Windows IPC机制进行广播，忽略所有传入连接
/// </summary>
public class WindowsBroadcastServer : IDisposable
{
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int RegisterWindowMessage(string lpString);
    
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool BroadcastSystemMessage(int dwFlags, ref int pdwRecipients, int uiMessage, 
        IntPtr wParam, IntPtr lParam);
    
    private const int BSF_POSTMESSAGE = 0x0010;
    private const int BSM_ALL_COMPONENTS = 0x0000;
    
    private const string MemoryMappedFileName = "Global\\ClassIsland_Broadcast_MMF";
    private const string GlobalEventName = "Global\\ClassIsland_Broadcast_Event";
    private const string MutexName = "Global\\ClassIsland_Broadcast_Mutex";
    
    private int _broadcastMessageId;
    private EventWaitHandle? _globalEvent;
    private Mutex? _mutex;
    private Timer? _heartbeatTimer;
    private bool _isRunning;
    private bool _disposed;
    
    private BroadcastData? _currentData;
    private readonly object _dataLock = new object();

    public WindowsBroadcastServer()
    {
        _broadcastMessageId = RegisterWindowMessage("ClassIsland_IPC_Broadcast");
        
        if (_broadcastMessageId == 0)
        {
            Console.WriteLine("[警告] 注册全局广播消息失败");
        }
    }

    public void Start()
    {
        if (_isRunning) return;
        
        try
        {
            try
            {
                _globalEvent = new EventWaitHandle(false, EventResetMode.AutoReset, GlobalEventName);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                _globalEvent = new EventWaitHandle(false, EventResetMode.AutoReset, GlobalEventName, out _);
            }
            
            try
            {
                _mutex = new Mutex(false, MutexName);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                _mutex = new Mutex(false, MutexName, out _);
            }
            
            InitializeMemoryMappedFile();
            
            _heartbeatTimer = new Timer(HeartbeatCallback, null, 5000, 5000);
            
            _isRunning = true;
            
            Console.WriteLine($"[IPC Bridge] Windows广播服务器已启动");
            Console.WriteLine($"  - 消息ID: {_broadcastMessageId}");
            Console.WriteLine($"  - 内存映射文件: {MemoryMappedFileName}");
            Console.WriteLine($"  - 全局事件: {GlobalEventName}");
            
            var startData = new BroadcastData
            {
                EventType = "ServerStarted",
                EventName = "广播服务器启动",
                Timestamp = DateTime.Now,
                EventData = new { Status = "running" }
            };
            Broadcast(startData);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 启动广播服务器失败: {ex.Message}");
        }
    }
    
    private void InitializeMemoryMappedFile()
    {
        try
        {
            using (var mmf = MemoryMappedFile.CreateOrOpen(
                MemoryMappedFileName, 
                1024 * 1024,
                MemoryMappedFileAccess.ReadWrite))
            {
                using (var stream = mmf.CreateViewStream())
                {
                    var initData = new BroadcastData
                    {
                        EventType = "Initialized",
                        EventName = "初始化完成",
                        Timestamp = DateTime.Now
                    };
                    var json = System.Text.Json.JsonSerializer.Serialize(initData);
                    var bytes = Encoding.UTF8.GetBytes(json);
                    var lenBytes = BitConverter.GetBytes(bytes.Length);
                    stream.Write(lenBytes, 0, lenBytes.Length);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[警告] 初始化内存映射文件失败: {ex.Message}");
        }
    }

    private void HeartbeatCallback(object? state)
    {
        if (!_isRunning) return;
        
        var heartbeatData = new BroadcastData
        {
            EventType = "Heartbeat",
            EventName = "心跳",
            Timestamp = DateTime.Now,
            EventData = new { IsRunning = true, TimestampTicks = DateTime.Now.Ticks }
        };
        
        Broadcast(heartbeatData);
    }

    public void Broadcast(BroadcastData data)
    {
        if (!_isRunning) return;
        
        lock (_dataLock)
        {
            _currentData = data;
        }
        
        Parallel.Invoke(
            () => BroadcastViaMemoryMappedFile(data),
            () => SignalGlobalEvent(),
            () => BroadcastWindowsMessage()
        );
    }
    
    private void BroadcastViaMemoryMappedFile(BroadcastData data)
    {
        try
        {
            using (var mmf = MemoryMappedFile.OpenExisting(MemoryMappedFileName))
            {
                var acquired = false;
                try
                {
                    acquired = _mutex?.WaitOne(100) ?? true;
                    if (acquired)
                    {
                        using (var stream = mmf.CreateViewStream())
                        {
                            var json = System.Text.Json.JsonSerializer.Serialize(data);
                            var bytes = Encoding.UTF8.GetBytes(json);
                            
                            var lenBytes = BitConverter.GetBytes(bytes.Length);
                            stream.Write(lenBytes, 0, lenBytes.Length);
                            stream.Write(bytes, 0, bytes.Length);
                            stream.Flush();
                        }
                    }
                }
                finally
                {
                    if (acquired)
                        _mutex?.ReleaseMutex();
                }
            }
        }
        catch (FileNotFoundException)
        {
            InitializeMemoryMappedFile();
            BroadcastViaMemoryMappedFile(data);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 内存映射文件广播失败: {ex.Message}");
        }
    }

    private void SignalGlobalEvent()
    {
        try
        {
            _globalEvent?.Set();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 全局事件信号失败: {ex.Message}");
        }
    }

    private void BroadcastWindowsMessage()
    {
        if (_broadcastMessageId == 0) return;
        
        try
        {
            int recipients = BSM_ALL_COMPONENTS;
            BroadcastSystemMessage(
                BSF_POSTMESSAGE,
                ref recipients,
                _broadcastMessageId,
                IntPtr.Zero,
                IntPtr.Zero);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[错误] 广播系统消息异常: {ex.Message}");
        }
    }

    public BroadcastData? GetLatestData()
    {
        lock (_dataLock)
        {
            return _currentData;
        }
    }

    public void Stop()
    {
        _isRunning = false;
        
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;
        
        var stopData = new BroadcastData
        {
            EventType = "ServerStopped",
            EventName = "广播服务器停止",
            Timestamp = DateTime.Now,
            EventData = new { Status = "stopped" }
        };
        Broadcast(stopData);
        
        Console.WriteLine("[IPC Bridge] Windows广播服务器已停止");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        
        Stop();
        _globalEvent?.Dispose();
        _mutex?.Dispose();
    }
}