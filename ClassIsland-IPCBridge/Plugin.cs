using System;
using System.Threading.Tasks;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClassIsland_IPCBridge;

/// <summary>
/// IPC Bridge 插件主入口
/// 将ClassIsland IPC事件桥接到Windows标准IPC广播
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    private WindowsBroadcastServer? _broadcastServer;
    private IpcBroadcastService? _ipcService;
    private ILogger<Plugin>? _logger;
    private bool _isInitialized = false;

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        _logger = this.GetService<ILogger<Plugin>>();
        _logger?.LogInformation("IPC Bridge Plugin 初始化中...");
        
        // 在应用启动后初始化服务
        AppBase.Current.AppStarted += OnAppStarted;
        AppBase.Current.AppExiting += OnAppExiting;
        
        _logger?.LogInformation("IPC Bridge Plugin 初始化完成");
    }
    
    /// <summary>
    /// 应用启动时的处理
    /// </summary>
    private void OnAppStarted(object? sender, EventArgs e)
    {
        if (_isInitialized) return;
        
        try
        {
            _logger?.LogInformation("应用已启动，正在启动IPC桥接服务...");
            
            // 启动Windows广播服务器
            _broadcastServer = new WindowsBroadcastServer(_logger!);
            _broadcastServer.Start();
            
            // 启动IPC监听服务
            _ipcService = new IpcBroadcastService(_broadcastServer, _logger!);
            
            // 异步启动，不阻塞主线程
            Task.Run(async () => await _ipcService.StartListeningAsync());
            
            _isInitialized = true;
            _logger?.LogInformation("IPC桥接服务已成功启动 - 广播模式");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "启动IPC桥接服务失败");
        }
    }
    
    /// <summary>
    /// 应用退出时的清理
    /// </summary>
    private void OnAppExiting(object? sender, EventArgs e)
    {
        _logger?.LogInformation("正在停止IPC桥接服务...");
        
        _ipcService?.Stop();
        _ipcService?.Dispose();
        _broadcastServer?.Stop();
        _broadcastServer?.Dispose();
        
        _logger?.LogInformation("IPC桥接服务已停止");
    }
}