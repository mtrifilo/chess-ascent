using System.Reflection;

namespace ChessAscent.Api.Application.Hosting;

/// <summary>
/// Whether the process is serving the API or only being run to describe it.
/// Start-up code in Infrastructure/ and Program.cs reads it; the API document
/// it concerns is in Web/.
/// </summary>
public static class HostingMode
{
    /// <summary>
    /// True while the build-time document generator, rather than a real
    /// server, is running the application.
    /// </summary>
    /// <remarks>
    /// LEARN: Microsoft.Extensions.ApiDescription.Server generates the document
    /// at build time by running Program.cs itself, inside a tool named
    /// GetDocument.Insider, with a stand-in server that never listens. Every
    /// line of Program.cs runs, so start-up work that needs the outside world
    /// (here, migrating the database) checks this first. Microsoft's
    /// documentation gives this entry-assembly check as the way to tell.
    /// </remarks>
    public static bool IsBuildTimeGeneration { get; } =
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}
