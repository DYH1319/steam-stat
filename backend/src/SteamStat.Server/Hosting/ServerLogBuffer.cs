using SteamStat.Core.Diagnostics;
using SteamStat.Core.Server;

namespace SteamStat.Server.Hosting;

/// <summary>
/// 最近的日志（内存环形缓冲，默认 2000 行），给网页和桌面端的「服务端日志」看。
/// 只保留 Information 及以上；写入前经 <see cref="DiagnosticsRedactor"/> 抹掉令牌、SteamID、邮箱等。
/// </summary>
internal sealed class ServerLogBuffer(TimeProvider timeProvider) : ILoggerProvider
{
    private const int Capacity = 2000;
    private const int MaxMessageLength = 2000;
    private readonly Queue<ServerLogLineDto> _lines = new();
    private readonly Lock _lock = new();
    private readonly DiagnosticsRedactor _redactor = new(DiagnosticsRedactionContext.Empty);

    public IReadOnlyList<ServerLogLineDto> Tail(int limit)
    {
        lock (_lock) return _lines.Skip(Math.Max(0, _lines.Count - limit)).ToList();
    }

    public ILogger CreateLogger(string categoryName) => new BufferLogger(this, categoryName);

    private void Append(LogLevel level, string category, string message)
    {
        var text = _redactor.Redact(message);
        if (text.Length > MaxMessageLength) text = text[..MaxMessageLength] + "…";
        var line = new ServerLogLineDto
        {
            At = timeProvider.GetUtcNow().ToUnixTimeSeconds(),
            Level = level switch
            {
                LogLevel.Critical or LogLevel.Error => "error",
                LogLevel.Warning => "warn",
                _ => "info"
            },
            Category = category.Length > 96 ? category[^96..] : category,
            Message = text
        };
        lock (_lock)
        {
            _lines.Enqueue(line);
            while (_lines.Count > Capacity) _lines.Dequeue();
        }
    }

    public void Dispose() { }

    private sealed class BufferLogger(ServerLogBuffer buffer, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information
            && !(logLevel < LogLevel.Warning && category.StartsWith("Microsoft.", StringComparison.Ordinal))
            && !(logLevel < LogLevel.Warning && category.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal));

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var message = formatter(state, exception);
            if (exception != null) message = $"{message} ({exception.GetType().Name})";
            buffer.Append(logLevel, category, message);
        }
    }
}
