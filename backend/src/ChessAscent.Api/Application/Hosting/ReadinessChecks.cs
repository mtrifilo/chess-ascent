namespace ChessAscent.Api.Application.Hosting;

/// <summary>
/// What a health check registers with to be part of the API's readiness. The
/// checks are registered with the adapters they check, in Infrastructure/,
/// and run by the readiness endpoint in Web/; both depend on this, and on
/// neither of each other.
/// </summary>
public static class ReadinessChecks
{
    /// <summary>
    /// The tag a health check registers with to be part of readiness, for
    /// example <c>AddHealthChecks().AddCheck(..., tags: [Tag])</c>.
    /// </summary>
    public const string Tag = "ready";
}
