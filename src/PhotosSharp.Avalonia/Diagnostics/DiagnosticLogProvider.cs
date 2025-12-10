using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace PhotosSharp.Avalonia.Diagnostics;

public sealed class DiagnosticLogProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<DiagnosticLogEntry> _entries = new();
    private readonly int _maxEntries;

    public DiagnosticLogProvider(int maxEntries = 1000)
    {
        _maxEntries = maxEntries;
    }

    public ILogger CreateLogger(string categoryName) => new DiagnosticLogger(categoryName, this);

    public void Dispose()
    {
    }

    internal void Add(DiagnosticLogEntry entry)
    {
        _entries.Enqueue(entry);
        while (_entries.Count > _maxEntries && _entries.TryDequeue(out _)) { }
    }

    public IReadOnlyList<DiagnosticLogEntry> GetSnapshot() => _entries.ToArray();
}

internal sealed class DiagnosticLogger : ILogger
{
    private readonly string _category;
    private readonly DiagnosticLogProvider _provider;

    public DiagnosticLogger(string category, DiagnosticLogProvider provider)
    {
        _category = category;
        _provider = provider;
    }

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => new NoopScope();

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var message = formatter(state, exception);
        string? correlation = null;
        string? account = null;

        if (state is IEnumerable<KeyValuePair<string, object>> kvps)
        {
            foreach (var kv in kvps)
            {
                if (kv.Key.Equals("CorrelationId", StringComparison.OrdinalIgnoreCase))
                {
                    correlation = kv.Value?.ToString();
                }
                else if (kv.Key.Equals("AccountId", StringComparison.OrdinalIgnoreCase))
                {
                    account = kv.Value?.ToString();
                }
            }
        }

        _provider.Add(new DiagnosticLogEntry(DateTimeOffset.UtcNow, logLevel, _category, message, correlation, account, exception?.Message));
    }

    private sealed class NoopScope : IDisposable
    {
        public void Dispose() { }
    }
}
