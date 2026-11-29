using ChessAscent.Api.Application.Games;

namespace ChessAscent.Api.Web.Games;

// LEARN: An endpoint filter wraps an endpoint's handler: InvokeAsync runs
// before it, calls `next` to run it (and any filters added after this one),
// and can then inspect or replace what it returned, or catch what it threw.
// It is the minimal API counterpart of an @Around aspect on the handler
// methods, or here of an MVC @ExceptionHandler in a @ControllerAdvice
// limited to some controllers; a HandlerInterceptor, which only runs before
// and after the handler, cannot replace what it returns. Added to a route
// group (see GameEndpoints), it applies to every endpoint in the group and to
// no other. Unlike middleware it runs after routing and parameter binding,
// so it sees the matched endpoint and its bound arguments in the invocation
// context.
/// <summary>
/// Answers 500 when a handler finds a saved game it cannot rebuild, a
/// computer game it cannot play, or a hint it cannot give, after logging
/// which game it was. The game is left as it is.
/// </summary>
internal sealed partial class SavedGameFaultFilter(ILogger<SavedGameFaultFilter> logger) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (UnrebuildableGameException exception)
        {
            LogUnrebuildable(logger, exception.GameId, exception.Reason);
            return TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }
        catch (ComputerGameFaultException exception)
        {
            if (exception.GameId is { } gameId)
            {
                LogUnplayable(logger, gameId, exception.Reason);
            }
            else
            {
                LogUnstartable(logger, exception.Reason);
            }

            return TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }
        catch (HintFaultException exception)
        {
            LogNoHint(logger, exception.GameId, exception.Reason);
            return TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Saved game {GameId} cannot be rebuilt: {Reason}.")]
    private static partial void LogUnrebuildable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Computer game {GameId} cannot be played: {Reason}.")]
    private static partial void LogUnplayable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "A computer game cannot be started: {Reason}.")]
    private static partial void LogUnstartable(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "No hint can be given in game {GameId}: {Reason}.")]
    private static partial void LogNoHint(ILogger logger, Guid gameId, string reason);
}
