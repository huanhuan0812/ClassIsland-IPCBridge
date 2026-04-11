using System;

namespace ClassIsland_IPCBridge;

/// <summary>
/// 广播数据结构
/// </summary>
[Serializable]
public class BroadcastData
{
    /// <summary>
    /// 事件类型
    /// </summary>
    public string EventType { get; set; } = "";
    
    /// <summary>
    /// 事件名称
    /// </summary>
    public string EventName { get; set; } = "";
    
    /// <summary>
    /// 时间戳
    /// </summary>
    public DateTime Timestamp { get; set; }
    
    /// <summary>
    /// 附加数据
    /// </summary>
    public object? EventData { get; set; }
    
    /// <summary>
    /// 来源插件
    /// </summary>
    public string Source { get; set; } = "ClassIsland IPC Bridge";
    
    public override string ToString()
    {
        return $"[{Timestamp:HH:mm:ss}] {EventName} ({EventType})";
    }
}

/// <summary>
/// 课程状态广播数据
/// </summary>
[Serializable]
public class LessonStateBroadcastData : BroadcastData
{
    /// <summary>
    /// 当前课程名称
    /// </summary>
    public string? CurrentLessonName { get; set; }
    
    /// <summary>
    /// 当前科目
    /// </summary>
    public string? CurrentSubject { get; set; }
    
    /// <summary>
    /// 剩余时间（秒）
    /// </summary>
    public int? RemainingSeconds { get; set; }
    
    /// <summary>
    /// 进度百分比
    /// </summary>
    public double? Progress { get; set; }
}