using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests;

/// <summary>
/// Keeps the exception a host logs when it fails to start, for
/// <see cref="ApiFactory"/>. StartUpFailureLogTests checks that the hosting
/// library still logs it under the event this listens for.
/// </summary>
internal sealed class StartUpFailureLog : ILoggerProvider, ILogger
{
    // The name of the event the host logs its start-up failure under.
    private const string StartUpFaulted = "HostedServiceStartupFaulted";

    private volatile Exception? _exception;

    /// <summary>The exception the host failed to start with, or null if it has logged none.</summary>
    public Exception? Exception => _exception;

    /// <summary>
    /// Adds this provider with a filter of its own, which outranks the
    /// application's category filters, so the event reaches it whatever
    /// levels the application's configuration sets.
    /// </summary>
    public void AddTo(ILoggingBuilder logging) =>
        logging.AddProvider(this).AddFilter<StartUpFailureLog>(category: null, LogLevel.Error);

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (eventId.Name == StartUpFaulted && exception is not null)
        {
            _exception = exception;
        }
    }

    public void Dispose()
    {
    }
}
