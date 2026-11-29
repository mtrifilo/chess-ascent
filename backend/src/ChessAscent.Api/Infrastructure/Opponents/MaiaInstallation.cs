using ChessAscent.Api.Infrastructure.Engine;

namespace ChessAscent.Api.Infrastructure.Opponents;

/// <summary>
/// Where <c>scripts/setup-maia.sh</c> installs Maia, and the engine-pool
/// settings that point the <see cref="MaiaOpponent.EngineKind"/> kind at it.
/// </summary>
/// <remarks>
/// The script installs into <c>maia/</c> under the engines directory (see
/// <see cref="EngineInstallation"/>): the Python environment in
/// <c>venv/</c> and the downloaded weights in <c>huggingface/</c>. The
/// program, the working directory and the weights' location are computed
/// from it here; everything else about the kind is in <c>appsettings.json</c>.
/// </remarks>
public static class MaiaInstallation
{
    private static readonly EngineInstallation Installation = new(
        MaiaOpponent.EngineKind,
        MaiaOpponent.EngineName,
        "scripts/setup-maia.sh",
        // LEARN: nameof(EngineKindOptions.ExecutablePath) is the string
        // "ExecutablePath": the member's name, without what qualifies it. The
        // compiler works it out, so it is a compile-time constant (it can
        // initialise a `const`) and costs nothing at run time. Java has no
        // counterpart; there the choice is a string literal, which nothing
        // checks, or reflection at run time. Here each key must match a
        // property of EngineKindOptions, which configuration binds by name: a
        // misspelt nameof does not compile, and the IDE's rename of the
        // property changes it too. It is also the usual way to name a
        // parameter in an exception: new ArgumentException(message,
        // nameof(kind)). ArgumentNullException.ThrowIfNull(configuration),
        // in EngineInstallation.AddTo, needs none: its second parameter is marked
        // [CallerArgumentExpression], so the compiler passes the text of the
        // argument, "configuration", by itself.
        new Dictionary<string, Func<string, string>>
        {
            // The environment's own interpreter, started directly: through a
            // shell or an activation script, Python would be a grandchild of
            // the API, which the engine client cannot stop.
            [nameof(EngineKindOptions.ExecutablePath)] = maia => Path.Combine(maia, "venv", "bin", "python"),
            [nameof(EngineKindOptions.WorkingDirectory)] = maia => maia,

            // Hugging Face's cache, where the set-up script put the weights.
            // Pointing it into the installation also keeps the library away
            // from the user's own cache, token and settings.
            [ConfigurationPath.Combine(nameof(EngineKindOptions.SetEnvironment), "HF_HOME")] = maia => Path.Combine(maia, "huggingface"),
        });

    /// <summary>
    /// Adds the settings that point the Maia kind at its installation, as
    /// defaults that every other configuration source overrides.
    /// </summary>
    /// <param name="configuration">The application's configuration, which already holds the environment variables.</param>
    /// <param name="contentRootPath">The API's content root, which can give the engines directory a default.</param>
    /// <exception cref="InvalidOperationException">
    /// The engines directory is set to a relative path; or there is none,
    /// and configuration does not give the kind's program, working directory
    /// and <c>HF_HOME</c> either.
    /// </exception>
    public static void AddMaiaInstallation(this IConfigurationManager configuration, string contentRootPath) =>
        Installation.AddTo(configuration, contentRootPath);
}
