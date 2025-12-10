using Microsoft.Extensions.Logging;

namespace PhotosSharp.Core.Logging;

public static class LogContext
{
    public static IDisposable BeginCorrelationScope(ILogger logger, string correlationId, string? accountId = null)
    {
        var state = accountId is null
            ? new Dictionary<string, object> { ["CorrelationId"] = correlationId }
            : new Dictionary<string, object> { ["CorrelationId"] = correlationId, ["AccountId"] = accountId };

        return logger.BeginScope(state) ?? NullScope.Instance;
    }

    public static string NewCorrelationId() => Guid.NewGuid().ToString("N");
}

internal sealed class NullScope : IDisposable
{
    public static NullScope Instance { get; } = new();
    public void Dispose() { }
}
