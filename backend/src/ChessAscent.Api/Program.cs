using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Application.Hosting;
using ChessAscent.Api.Infrastructure.Accounts;
using ChessAscent.Api.Infrastructure.Database;
using ChessAscent.Api.Infrastructure.Engine;
using ChessAscent.Api.Infrastructure.Games;
using ChessAscent.Api.Infrastructure.Hints;
using ChessAscent.Api.Infrastructure.Opponents;
using ChessAscent.Api.Web.Accounts;
using ChessAscent.Api.Web.ApiDocument;
using ChessAscent.Api.Web.AppVersion;
using ChessAscent.Api.Web.Games;
using ChessAscent.Api.Web.Health;
using ChessAscent.Api.Web.Json;
using ChessAscent.Api.Web.Security;

// LEARN: The project's code sits in four top-level folders, each split
// into one folder per feature (Games, Accounts, Hints, Opponents and so on).
// A feature has a folder only in the layers it has code in: Accounts, for
// one, is all in Web/. The four do the jobs of the packages of a layered
// Spring application:
//   - Web/ is the @RestController layer: endpoints, request and response
//     types and the mapping between them and the code below, with what a
//     Spring application configures for HTTP alongside (Jackson, the
//     security filter chain, springdoc's API document).
//   - Application/ is the place of the @Service layer: what the application
//     does for a player, and the interfaces it needs from outside the
//     process, such as an opponent and a source of hints. Its use cases
//     are registered in the container by Application/ itself (see
//     GameUseCaseServices), and its interfaces by Infrastructure/, each with
//     an implementation from there.
//   - Domain/ is the domain package: the application's concepts and their
//     rules, with no reference to a web framework, a database or a process,
//     only to .NET and ChessAscent.Chess.
//   - Infrastructure/ holds the @Repository classes and every other adapter
//     to the outside world: the database (EF Core in JPA's place) and the
//     chess engines, which run as child processes. It implements the
//     interfaces that Application/ declares.
// Dependencies point inwards: Web/ and Infrastructure/ use Application/ and
// Domain/, Application/ uses Domain/, and Web/ and Infrastructure/ do not
// use each other. For the engines one arrow is turned round from a
// layered Spring application, where the service package depends on the
// package that talks to the outside: IOpponent and IHintProvider live in
// Application/, and Infrastructure/ depends on Application/ to implement
// them (dependency inversion, or "ports and adapters"). The saved games
// are reached the same way, through ISavedGames, which GameStore in
// Infrastructure/ implements. This file stands outside the four and
// wires them together: it calls the service registration methods of
// Application/, Infrastructure/ and Web/ and the middleware and endpoint
// methods of Infrastructure/ and Web/, and runs the database migration.
//
// Two differences from Java. A namespace is not tied to a directory as a
// package is; this project names each namespace after its folder
// (ChessAscent.Api.Web.Games for Web/Games) by convention. And the four
// folders are one project, so one assembly, not four Maven modules: the
// compiler accepts a reference in any direction, and `internal` (visible
// anywhere in the assembly, wider than package-private) spans all of them.
// The direction is a convention: neither the build nor a test checks it,
// and several files break it. The hint and resignation endpoints take
// GameStore from Infrastructure/ directly, as a controller calling a
// repository would;
// the account services wire Identity to the database from Web/; the
// registration code in Infrastructure/ tags its readiness checks with
// HealthEndpoints.ReadinessTag from Web/; and IOpponent, IHintProvider and
// the results of the saved games' operations in Application/ import
// Infrastructure/ namespaces so that their doc comments can link to the
// classes that implement them.

// LEARN: This file has no class and no `static void Main`. C# allows one file
// per application to hold "top-level statements": the compiler wraps them in
// a generated `Program` class with a `Main` method. Execution starts at the
// first line below, the way SpringApplication.run(...) is the whole of a
// Spring Boot main method, except that here the configuration is not spread
// over annotated classes found by scanning. It is all written out in order
// in this file.

// LEARN: The builder is where the application is assembled before it runs.
// It already holds configuration (appsettings.json, then
// appsettings.{Environment}.json, then user secrets in Development, then
// environment variables, then command-line arguments, each overriding the
// last, much like Spring's
// property sources), logging, and an empty dependency-injection container.
var builder = WebApplication.CreateBuilder(args);

// Points the engine pool's Maia and Fairy-Stockfish kinds at where
// scripts/setup-maia.sh and scripts/setup-fairy-stockfish.sh install them
// (see EngineInstallation).
builder.Configuration.AddMaiaInstallation(builder.Environment.ContentRootPath);
builder.Configuration.AddFairyStockfishInstallation(builder.Environment.ContentRootPath);

// LEARN: Service registration. builder.Services is the DI container, the
// counterpart of Spring's ApplicationContext. There is no classpath scanning
// and no @Component: a service exists only if a line here adds it. The Add...
// methods are extension methods that each register a group of related
// services, which is roughly what a Spring Boot starter's auto-configuration
// does for you, except that you call them yourself. Each registration has a
// lifetime: Singleton (one instance), Scoped (one per HTTP request) or
// Transient (new on every resolve).
//
// AddProblemDetails makes errors use the RFC 9457 "problem details" JSON
// shape. AddHealthChecks registers the service that runs health checks.
// AddDatabase registers the EF Core context for PostgreSQL and the readiness
// check that the database answers. AddEnginePool registers the pool of chess
// engine processes, the hosted service that starts and stops them, and the
// readiness check that every configured kind has a working process.
// AddApiDocument registers the OpenAPI document that describes the endpoints
// below. AddValidation checks request bodies against their validation
// attributes (see AccountContracts). AddJsonConventions sets how bodies are
// read and written. AddAccounts registers ASP.NET Core Identity, the session
// cookie and authorization, and AddAccountStore where Identity keeps the
// accounts. AddGames registers the store that saves and
// loads games, and the chess rules. AddGameUseCases registers the use cases
// the game endpoints call, which use the store, the chess rules and the
// opponent. AddOpponent registers the computer
// opponent, and AddHints the source of hints, both of which play through the
// engine pool; configuration can put the end-to-end test's stand-in, which
// needs no engine, in place of the opponent (see OpponentServices).
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddJsonConventions();
builder.Services.AddHealthChecks();
builder.Services.AddDatabase();
builder.Services.AddEnginePool();
builder.Services.AddApiDocument();
builder.Services.AddAccounts();
builder.Services.AddAccountStore();
builder.Services.AddGames();
builder.Services.AddGameUseCases();
builder.Services.AddOpponent(builder.Configuration, builder.Environment);
builder.Services.AddHints();

// LEARN: Build() freezes the container: no services can be added after this
// line. What comes next configures how requests are handled.
var app = builder.Build();

// LEARN: `await` at the top level makes the generated Main method return a
// Task (`static async Task Main`), so start-up code can await async methods.
// It does not free the main thread: the compiler's real entry point waits on
// that Task until the application stops, as app.Run() would. The schema is
// brought up to date before the API accepts a request, and if the database
// cannot be reached the exception ends the process here. The build-time
// OpenAPI generator also runs this file, and must not need a database.
if (!HostingMode.IsBuildTimeGeneration)
{
    await app.ApplyPendingMigrationsAsync();
}

// LEARN: The middleware pipeline. Each Use... call adds a step that a request
// passes through on the way in, and the response passes back through in
// reverse order on the way out, like a chain of servlet filters. Order is
// exactly the order of these lines (there is no @Order annotation), and it
// matters: a step only sees what happens in the steps added after it.
//
// The exception handler goes first so that it wraps everything else. An
// unhandled exception anywhere later becomes a 500 problem-details response
// with no stack trace in the body.
app.UseExceptionHandler();

// A response that leaves the pipeline with an error status and no body, such
// as the 404 for an unknown path, gets a body here: problem details when the
// request accepts JSON, as every request from the front end does, and plain
// text when its Accept header rules JSON out. The steps below rely on it for
// their 401 and 403 answers.
app.UseStatusCodePages();

// A state-changing request that a page on another origin started is refused
// before anything reads its cookie (see CrossSiteRequests).
app.UseCrossSiteRequestRefusal();

// LEARN: Authentication and authorization are two middleware steps, and they
// do different jobs. Authentication reads the request's credentials (here,
// the session cookie) and sets HttpContext.User to the signed-in user, or to
// an anonymous user if there is no valid cookie. It never refuses a request.
// Authorization then reads the policy on the endpoint that routing matched
// (RequireAuthorization, in AccountEndpoints) and, if HttpContext.User does
// not satisfy it, stops the request: a challenge (401) for an anonymous user,
// a forbid (403) for a signed-in user who lacks the permission. Spring
// Security does both inside its one filter chain, in an order it fixes for
// you; here each is a line in the pipeline, so the order is yours. Swapped,
// authorization would see every caller as anonymous. Both must also come
// after routing, which WebApplication runs before the first step above.
// Leaving the two lines out does not leave them out: WebApplication then adds
// both by itself, ahead of the exception handler, where a 401 would get no
// problem-details body.
app.UseAuthentication();
app.UseAuthorization();

// LEARN: Endpoints. WebApplication adds routing to the pipeline itself: it
// matches the route before the middleware above runs, and calls the matched
// endpoint after it. So these Map... calls only declare routes, and the
// handlers they name still run inside the exception handler. Each feature
// maps its own routes through an extension method, which keeps this file a
// table of contents rather than a list of handlers.
app.MapHealthEndpoints();
app.MapAppVersionEndpoints();
app.MapAccountEndpoints();
app.MapGameEndpoints();
app.MapApiDocumentInDevelopment();

await app.RunAsync();
