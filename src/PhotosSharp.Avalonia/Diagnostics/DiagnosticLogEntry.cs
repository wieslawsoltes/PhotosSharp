using Microsoft.Extensions.Logging;

namespace PhotosSharp.Avalonia.Diagnostics;

public sealed record DiagnosticLogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Category,
    string Message,
    string? CorrelationId,
    string? AccountId,
    string? Exception);
