using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace ClassIsland_IPCBridge;

/// <summary>
/// Windows标准IPC广播服务器
/// 使用多种Windows IPC机制进行广播，忽略所有传入连接
/// </summary>
public class WindowsBroadcastServer : IDisposable
{
    // Windows API 声明
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int RegisterWindowMessage(string lpString);
    
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool BroadcastSystemMessage(uint dwFlags, ref int pdwRecipients, int uiMessage, 
        IntPtr wParam, IntPtr lParam);
    
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateFileMapping(IntPtr hFile, IntPtr lpAttributes, uint flProtect, 
        uint dwMaximumSizeHigh, uint dwMaximumSizeLow, string lpName);
    
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, 
        uint dwFileOffsetHigh, uint dwFileOffsetLow, uint dwNumberOfBytesToMap);
    
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);
    
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
    
    private const uint PAGE_READWRITE = 0x04;
    private const uint FILE_MAP_ALL_ACCESS = 0xF001F;
    private const uint BSF_POSTMESSAGE = 0x0010;
    private const int BSM_ALL_COMPONENTS = 0x0000;
    
    private const string MemoryMappedFileName = "Global\\ClassIsland_Broadcast_MMF";
    private const string GlobalEventName = "Global\\ClassIsland_Broadcast_Event";
    private const string MutexName = "Global\\ClassIsland_Broadcast_Mutex";
    
    private readonly ILogger _logger;
    private int _broadcastMessageId;
    private EventWaitHandle? _globalEvent;
    private Mutex? _mutex;
    private Timer? _heartbeatTimer;
    private bool _isRunning;
    private bool _disposed;
    
    private IntPtr _fileMappingHandle = IntPtr.Zero;
    private IntPtr _mappedViewHandle = IntPtr.Zero;
    
    // 当前最新的广播数据
    private BroadcastData? _currentData;
    private readonly object _dataLock = new object();

    public WindowsBroadcastServer(ILogger logger)
    {
        _logger = logger;
        _broadcastMessageId = RegisterWindowMessage("ClassIsland_IPC_Broadcast");
        
        if (_broadcastMessageId == 0)
        {
            _logger.LogWarning("注册全局广播消息失败");
        }
    }

    /// <summary>
    /// 启动广播服务器
    /// </summary>
    public void Start()
    {
        if (_isRunning) return;
        
        try
        {
            // 创建全局事件
            _globalEvent = new EventWaitHandle(false, EventResetMode.AutoReset, GlobalEventName);
            
            // 创建互斥锁
            _mutex = new Mutex(false, MutexName);
            
            // 创建内存映射文件
            CreateMemoryMappedFile();
            
            // 启动心跳广播
            _heartbeatTimer = new Timer(HeartbeatCallback, null, 0, 5000);
            
            _isRunning = true;
            _logger.LogInformation($"Windows广播服务器已启动");
            _logger.LogInformation($"  - 消息ID: {_broadcastMessageId}");
            _logger.LogInformation($"  - 内存映射文件: {MemoryMappedFileName}");
            _logger.LogInformation($"  - 全局事件: {GlobalEventName}");
            
            // 广播服务器启动通知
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
            _logger.LogError(ex, "启动广播服务器失败");
        }
    }
    
    /// <summary>
    /// 创建内存映射文件
    /// </summary>
    private void CreateMemoryMappedFile()
    {
        try
        {
            // 创建内存映射文件（1MB）
            _fileMappingHandle = CreateFileMapping(
                (IntPtr)(-1),  // INVALID_HANDLE_VALUE
                IntPtr.Zero,
                PAGE_READWRITE,
                0,
                1024 * 1024,
                MemoryMappedFileName);
            
            if (_fileMappingHandle == IntPtr.Zero)
            {
                _logger.LogWarning($"创建内存映射文件失败: {Marshal.GetLastWin32Error()}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "创建内存映射文件失败");
        }
    }

    /// <summary>
    /// 心跳回调
    /// </summary>
    private void HeartbeatCallback(object? state)
    {
        if (!_isRunning) return;
        
        var heartbeatData = new BroadcastData
        {
            EventType = "Heartbeat",
            EventName = "心跳",
            Timestamp = DateTime.Now,
            EventData = new { IsRunning = true, Timestamp = DateTime.Now.Ticks }
        };
        
        Broadcast(heartbeatData);
    }

    /// <summary>
    /// 广播数据到所有客户端
    /// </summary>
    public void Broadcast(BroadcastData data)
    {
        if (!_isRunning) return;
        
        lock (_dataLock)
        {
            _currentData = data;
        }
        
        // 使用多种方式广播
        BroadcastViaMemoryMappedFile(data);
        SignalGlobalEvent();
        BroadcastWindowsMessage();
    }

    /// <summary>
    /// 通过内存映射文件广播
    /// </summary>
    private void BroadcastViaMemoryMappedFile(BroadcastData data)
    {
        try
        {
            using (var mmf = MemoryMappedFile.CreateOrOpen(
                MemoryMappedFileName, 
                1024 * 1024,
                MemoryMappedFileAccess.ReadWrite))
            {
                if (_mutex?.WaitOne(100) == true)
                {
                    try
                    {
                        using (var stream = mmf.CreateViewStream())
                        {
                            var json = System.Text.Json.JsonSerializer.Serialize(data);
                            var bytes = Encoding.UTF8.GetBytes(json);
                            
                            // 写入格式: [4字节长度][数据][4字节校验]
                            var lenBytes = BitConverter.GetBytes(bytes.Length);
                            stream.Write(lenBytes, 0, lenBytes.Length);
                            stream.Write(bytes, 0, bytes.Length);
                            
                            // 写入简单的校验和
                            var checksum = CalculateChecksum(bytes);
                            var checksumBytes = BitConverter.GetBytes(checksum);
                            stream.Write(checksumBytes, 0, checksumBytes.Length);
                            
                            stream.Flush();
                        }
                    }
                    finally
                    {
                        _mutex.ReleaseMutex();
                    }
                }
            }
            
            _logger.LogDebug($"内存映射文件广播: {data.EventType}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "内存映射文件广播失败");
        }
    }
    
    /// <summary>
    /// 计算校验和
    /// </summary>
    private int CalculateChecksum(byte[] data)
    {
        int checksum = 0;
        foreach (byte b in data)
        {
            checksum = (checksum + b) & 0xFFFF;
        }
        return checksum;
    }

    /// <summary>
    /// 触发全局事件信号
    /// </summary>
    private void SignalGlobalEvent()
    {
        try
        {
            _globalEvent?.Set();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "全局事件信号失败");
        }
    }

    /// <summary>
    /// 通过Windows消息广播
    /// </summary>
    private void BroadcastWindowsMessage()
    {
        if (_broadcastMessageId == 0) return;
        
        try
        {
            int recipients = BSM_ALL_COMPONENTS;
            bool result = BroadcastSystemMessage(
                BSF_POSTMESSAGE,
                ref recipients,
                _broadcastMessageId,
                IntPtr.Zero,
                IntPtr.Zero);
            
            if (!result)
            {
                _logger.LogDebug($"广播系统消息失败: {Marshal.GetLastWin32Error()}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "广播系统消息异常");
        }
    }

    /// <summary>
    /// 获取最新的广播数据
    /// </summary>
    public BroadcastData? GetLatestData()
    {
        lock (_dataLock)
        {
            return _currentData;
        }
    }

    /// <summary>
    /// 停止广播服务器
    /// </summary>
    public void Stop()
    {
        _isRunning = false;
        
        _heartbeatTimer?.Dispose();
        _heartbeatTimer = null;
        
        // 广播服务器停止通知
        var stopData = new BroadcastData
        {
            EventType = "ServerStopped",
            EventName = "广播服务器停止",
            Timestamp = DateTime.Now,
            EventData = new { Status = "stopped" }
        };
        Broadcast(stopData);
        
        // 清理内存映射
        if (_mappedViewHandle != IntPtr.Zero)
        {
            UnmapViewOfFile(_mappedViewHandle);
            _mappedViewHandle = IntPtr.Zero;
        }
        
        if (_fileMappingHandle != IntPtr.Zero)
        {
            CloseHandle(_fileMappingHandle);
            _fileMappingHandle = IntPtr.Zero;
        }
        
        _logger.LogInformation("Windows广播服务器已停止");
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