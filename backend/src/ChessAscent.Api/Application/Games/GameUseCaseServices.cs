namespace ChessAscent.Api.Application.Games;

public static class GameUseCaseServices
{
    /// <summary>
    /// Registers the games use cases, which the games endpoints take as
    /// handler parameters. What they need from outside is registered by
    /// Infrastructure/: <see cref="ISavedGames"/>, the computer opponent, the
    /// source of hints and the chess rules.
    /// </summary>
    public static IServiceCollection AddGameUseCases(this IServiceCollection services)
    {
        // LEARN: A service's lifetime follows its dependencies. Each use case
        // takes an ISavedGames, which is Scoped because the implementation
        // behind it uses the request's database context (Program.cs names the
        // three lifetimes). So the use cases are Scoped too: one instance per
        // request, given that request's saved games. A Spring @Service is a
        // singleton, and can hold a repository all the same, because what
        // Spring injects for an EntityManager is a shared proxy that finds the
        // current transaction's EntityManager on each call. .NET injects the
        // object itself, so a Singleton use case would keep the database
        // context of the first request that created it and share it with every later
        // one, at once; in Development the container refuses to build such a
        // graph. The opponent, the source of hints, the chess rules and the
        // logger are Singletons, which a Scoped service may take: it is the
        // other way round that is refused.
        services.AddScoped<CreateGame>();
        services.AddScoped<ReadGame>();
        services.AddScoped<ListGames>();
        services.AddScoped<PlayMove>();
        services.AddScoped<GiveHint>();
        services.AddScoped<ResignGame>();

        return services;
    }
}
