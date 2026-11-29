using ChessAscent.Api.Infrastructure.Database;
using ChessAscent.Api.Infrastructure.Engine;
using ChessAscent.Api.Infrastructure.Hints;
using ChessAscent.Api.Infrastructure.Opponents;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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

    protected override IHost CreateHost(IHostBuilder builder)
    {
        lock (StartUpLock)
        {
            return base.CreateHost(builder);
        }
    }
}
