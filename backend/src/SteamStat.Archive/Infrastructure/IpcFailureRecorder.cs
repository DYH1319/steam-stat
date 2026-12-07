namespace ElectronNet.Infrastructure;

/// <summary>把 IPC 处理器的失败上报给崩溃报告。</summary>
internal interface IIpcFailureRecorder
{
    void RecordIpcFailure(string endpoint, Exception exception);
}
