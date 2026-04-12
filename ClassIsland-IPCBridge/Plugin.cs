using System;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIsland_IPCBridge;

/// <summary>
/// IPC Bridge 插件主入口
/// 将ClassIsland IPC事件桥接到Windows标准IPC广播
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    private WindowsBroadcastServer? _broadcastServer;
    private IpcBridgeService? _ipcBridgeService;
    private bool _isInitialized = false;

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // 使用 Console.WriteLine 输出日志（插件初始化时日志系统可能未就绪）
        Console.WriteLine("========================================");
        Console.WriteLine($"IPC Bridge Plugin v1.0 初始化中...");
        Console.WriteLine($"插件ID: ClassIsland_IPCBridge");
        Console.WriteLine($"插件名称: ClassIsland IPC Bridge");
        Console.WriteLine("========================================");
        
        // 订阅应用启动完成事件，在应用启动后再初始化服务
        AppBase.Current.AppStarted += OnAppStarted;
        AppBase.Current.AppStopping += OnAppExiting;
    }
    
    /// <summary>
    /// 应用启动完成后的处理
    /// </summary>
    private void OnAppStarted(object? sender, EventArgs e)
    {
        if (_isInitialized) return;
        
        try
        {
            Console.WriteLine("应用已启动，正在启动IPC桥接服务...");
            
            // 启动Windows广播服务器
            _broadcastServer = new WindowsBroadcastServer();
            _broadcastServer.Start();
            
            // 启动IPC桥接服务
            _ipcBridgeService = new IpcBridgeService(_broadcastServer);
            _ipcBridgeService.Start();
            
            _isInitialized = true;
            Console.WriteLine("========================================");
            Console.WriteLine("IPC桥接服务已成功启动 - 广播模式");
            Console.WriteLine($"广播名称: Global\\ClassIsland_Broadcast_MMF");
            Console.WriteLine($"事件名称: Global\\ClassIsland_Broadcast_Event");
            Console.WriteLine("========================================");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"启动IPC桥接服务失败: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }
    }
    
    /// <summary>
    /// 应用退出时的清理
    /// </summary>
    private void OnAppExiting(object? sender, EventArgs e)
    {
        Console.WriteLine("正在停止IPC桥接服务...");
        
        _ipcBridgeService?.Stop();
        _broadcastServer?.Stop();
        
        Console.WriteLine("IPC桥接服务已停止");
    }
}