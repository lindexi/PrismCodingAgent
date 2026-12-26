namespace AgentLib.Coding.Applications.WorkTasks;

/// <summary>活动工作任务的当前会话和执行状态。</summary>
public sealed record WorkTaskState(Guid SessionId, CodingWorkTaskOperationState Operation);

/// <summary>工作任务的单次或循环执行状态。</summary>
public enum CodingWorkTaskOperationState
{
    Idle,
    Running,
    Compressing,
    Finalizing,
    LoopRunning,
    LoopCompressing,
    LoopFinalizing,
    LoopWaitingToRetry,
}
