namespace ElectronNet.Features.Nintendo;

/// <summary>应用内的任天堂登录窗口。测试里换成假的。</summary>
internal interface INintendoLoginWindow
{
    /// <summary>打开登录页。截获到回调时调用 onCallback，用户关掉窗口时调用 onClosed。返回是否打开成功。</summary>
    Task<bool> OpenAsync(Uri url, Action<string> onCallback, Action onClosed, CancellationToken cancellationToken = default);

    void Close();
}
