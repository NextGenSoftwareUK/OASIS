using System;
using Microsoft.Extensions.Logging;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>Writes a delivery worker's warnings to the test output. The worker reports a mark it could not write, or a
/// refill batch that failed, only there.</summary>
internal sealed class ConsoleWarningLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel)) Console.WriteLine($"WORKER|{logLevel}|{formatter(state, exception)}|{exception?.Message}");
    }
}
