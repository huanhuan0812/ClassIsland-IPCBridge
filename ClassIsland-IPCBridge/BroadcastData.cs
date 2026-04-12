using System;

namespace ClassIsland_IPCBridge;

/// <summary>
/// 广播数据结构
/// </summary>
[Serializable]
public class BroadcastData
{
    public string EventType { get; set; } = "";
    public string EventName { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public object? EventData { get; set; }
    public string Source { get; set; } = "ClassIsland IPC Bridge";
    
    public override string ToString()
    {
        return $"[{Timestamp:HH:mm:ss}] {EventName} ({EventType})";
    }
}

/// <summary>
/// 课程信息广播数据
/// </summary>
[Serializable]
public class LessonInfoBroadcastData : BroadcastData
{
    public string? CurrentSubjectName { get; set; }
    public string? CurrentSubjectId { get; set; }
    public string? CurrentTimeStart { get; set; }
    public string? CurrentTimeEnd { get; set; }
    public string? ClassPlanName { get; set; }
    public string? CurrentState { get; set; }
    public bool IsTimerRunning { get; set; }
    public int OnClassLeftSeconds { get; set; }
    public int OnBreakingLeftSeconds { get; set; }
    public string? NextClassSubjectName { get; set; }
    public string? NextClassTime { get; set; }
}

/// <summary>
/// 完整状态广播数据
/// </summary>
[Serializable]
public class FullStateBroadcastData : LessonInfoBroadcastData
{
    public int CurrentSelectedIndex { get; set; }
    public bool IsClassPlanEnabled { get; set; }
    public bool IsClassPlanLoaded { get; set; }
    public bool IsLessonConfirmed { get; set; }
    public string? NextClassTimeStart { get; set; }
    public string? NextClassTimeEnd { get; set; }
    public string? NextBreakingTimeStart { get; set; }
    public string? NextBreakingTimeEnd { get; set; }
    public bool IsCurrentProfileTrusted { get; set; }
    public string? CurrentProfilePath { get; set; }
    public string? CurrentClassPlanName { get; set; }  // 添加这个属性
}