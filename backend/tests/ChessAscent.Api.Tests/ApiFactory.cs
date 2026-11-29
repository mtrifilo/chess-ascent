using System.Runtime.ExceptionServices;
using ChessAscent.Api.Infrastructure.Database;
using ChessAscent.Api.Infrastructure.Engine;
using ChessAscent.Api.Infrastructure.Hints;
using ChessAscent.Api.Infrastructure.Opponents;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests;

// LEARN: WebApplicationFactory<Program> starts the real application from
// Program.cs, with its real services and middleware, on an in-memory server,
// and CreateClient() returns an HttpClient wired straight to it. It is the
// counterpart of @SpringBootTest with MockMvc or TestRestTemplate: no port is
// opened and no network is involved, but every request goes through the full
// pipeline, including the start-up migrations.
//
// LEARN: A test class receives this factory as a class fixture, and xUnit v3
// passes the shared PostgresFixture (an assembly fixture) to its constructor.
// So each test class gets its own running application, and all of them use
// one database (see AssemblyInfo.cs for what that asks of tests that write),
// the way a Spring test context points every @SpringBootTest at one
// @ServiceConnection container.
/// <summary>
/// Runs the API against a <see cref="PostgresFixture"/> rather than the
/// connection string in appsettings.Development.json.
/// </summary>
public sealed class ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    /// <summary>The configuration key the API reads its connection string from.</summary>
    public static readonly string ConnectionStringKey =
        ConfigurationPath.Combine("ConnectionStrings", DatabaseServices.ConnectionStringName);

    // Test classes run in parallel, so without this their applications would
    // start, and run their start-up migrations, at the same moment against
    // one database. That is not safe on PostgreSQL once more than one
    // migration is pending: see StartupMigrations. CreateHost returns once
    // Program.cs has migrated and the host has started, so holding a lock
    // around it lets the first application migrate while the others wait,
    // and then find nothing to do. WithWebHostBuilder's factories start
    // through this method too.
    private static readonly Lock StartUpLock = new();

    // The kinds appsettings.json configures for the real engines.
    private static readonly string[] RealEngineKinds = [MaiaOpponent.EngineKind, FairyStockfishHintProvider.EngineKind];

    /// <summary>
    /// Which of the real engines' kinds, as its configuration describes
    /// them, the application keeps: none unless set. On a machine where the
    /// set-up scripts have run, every test class's application would
    /// otherwise start the engines, and where they have not, readiness would
    /// fail. Without its kind, the application's IOpponent answers every
    /// request with OpponentFailed, and its IHintProvider with HintFailed.
    /// Their own tests build an engine pool around the fake engine (see
    /// MaiaOpponentTests and FairyStockfishHintProviderTests). Kinds a test
    /// configures for itself are kept.
    /// </summary>
    public IReadOnlyCollection<string> KeptEngineKinds { get; init; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // A setting given here outranks every configuration file the
        // application loads, so the API cannot reach the development database.
        builder.UseSetting(ConnectionStringKey, postgres.ConnectionString);

        // PostConfigure runs after the configuration is bound, and before
        // the options are validated and the pool reads them.
        builder.ConfigureServices(services => services.PostConfigure<EnginePoolOptions>(options =>
        {
            foreach (var kind in RealEngineKinds.Except(KeptEngineKinds))
            {
                options.Kinds.Remove(kind);
            }
        }));
    }

    // base.CreateHost builds the host, which runs Program.cs on a thread of
    // its own, and then waits for that thread to start it. When start-up
    // fails, that thread disposes the host as it leaves Program.cs, and if
    // it does so before the wait has begun, the wait fails with an
    // ObjectDisposedException in place of the start-up error. The host logs
    // the error before it disposes itself, so it is thrown from here instead,
    // as the wait would have thrown it. Without a logged error, the
    // ObjectDisposedException goes through as it is.
    protected override IHost CreateHost(IHostBuilder builder)
    {
        var startUpFailure = new StartUpFailureLog();
        builder.ConfigureLogging(logging => logging
            .AddProvider(startUpFailure)
            .AddFilter<StartUpFailureLog>(category: null, LogLevel.Error));

        // LEARN: ExceptionDispatchInfo.Throw rethrows an exception that was
        // thrown somewhere else, here on another thread, and keeps its stack
        // trace from there, adding this place to it. `throw failure;` would
        // start the trace again from this line, so the error would seem to
        // come from here. Java keeps the trace a Throwable recorded when it
        // was created however it is rethrown, so it has no need of this.
        lock (StartUpLock)
        {
            try
            {
                return base.CreateHost(builder);
            }
            catch (ObjectDisposedException) when (startUpFailure.Exception is { } failure)
            {
                ExceptionDispatchInfo.Throw(failure);
                throw;
            }
        }
    }

    /// <summary>Keeps the exception the host logs when it fails to start.</summary>
    private sealed class StartUpFailureLog : ILoggerProvider, ILogger
    {
        // The name of the event the host logs its start-up failure under.
        private const string StartUpFaulted = "HostedServiceStartupFaulted";

        private volatile Exception? _exception;

        public Exception? Exception => _exception;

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
}
