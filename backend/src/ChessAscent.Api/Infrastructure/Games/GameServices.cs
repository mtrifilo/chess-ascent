using ChessAscent.Api.Application.Games;
using ChessAscent.Chess;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ChessAscent.Api.Infrastructure.Games;

public static class GameServices
{
    /// <summary>
    /// Registers <see cref="GameStore"/>, which saves and loads games, as
    /// itself and as the <see cref="ISavedGames"/> the game use cases need,
    /// and the chess rules the games are played under.
    /// </summary>
    public static IServiceCollection AddGames(this IServiceCollection services)
    {
        // Holds no state, so one instance serves every request.
        services.TryAddSingleton<IChessRules, ChessRules>();

        // LEARN: TryAddSingleton registers the service only if nothing is
        // registered for its type yet. AddSingleton would add a second
        // registration, and resolving a type that has several returns the
        // last one added. Spring's nearest equivalent is
        // @ConditionalOnMissingBean.
        services.TryAddSingleton(TimeProvider.System);

        // Scoped, because it uses the request's AppDbContext.
        services.AddScoped<GameStore>();

        // LEARN: This line is where Application/'s interface meets its
        // implementation. Spring would find the one bean whose class
        // implements the interface by scanning; here the pairing is written
        // out. It is a factory rather than AddScoped<ISavedGames, GameStore>(),
        // which would be a second registration with instances of its own: a
        // request that asked for both ISavedGames and GameStore would get
        // two stores. Asking the request's scope for the GameStore registered
        // above keeps one store per request whichever type is asked for, as
        // Spring's single bean behind two types would be. GameStore holds
        // nothing but the request's context and clock, so two would behave
        // the same today; the factory keeps that true whatever it holds
        // later.
        services.AddScoped<ISavedGames>(provider => provider.GetRequiredService<GameStore>());

        return services;
    }
}
