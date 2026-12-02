using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Gateway.Tests.Support;

/// <summary>
/// A logger that keeps every log line in memory so tests can assert on what was logged (level and message).
/// </summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLog> _logs = new();

    public IReadOnlyCollection<CapturedLog> Logs => _logs;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _logs);

    public void Dispose()
    {
    }

    /// <summary>
    /// The logger handed out per category; it formats each message and adds it to the shared queue. Thread-safe,
    /// because requests run in parallel.
    /// </summary>
    private sealed class CapturingLogger(string category, ConcurrentQueue<CapturedLog> logs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            logs.Enqueue(new CapturedLog { Category = category, Level = logLevel, Message = formatter(state, exception) });
    }
}

/// <summary>
/// One captured log line: category, level and formatted message.
/// </summary>
public sealed record CapturedLog
{
    public required string Category { get; init; }
    public required LogLevel Level { get; init; }
    public required string Message { get; init; }
}
