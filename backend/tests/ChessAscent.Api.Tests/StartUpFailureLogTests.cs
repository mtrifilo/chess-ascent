using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ChessAscent.Api.Tests;

// ApiFactory reports a failed start-up through StartUpFailureLog only when
// the start races with the host's disposal, which no test can bring about on
// demand. This checks, without the race, that a host which fails to start
// still logs its error where StartUpFailureLog finds it.
public sealed class StartUpFailureLogTests
{
    [Fact]
    public async Task KeepsTheExceptionTheHostFailsToStartWith()
    {
        var log = new StartUpFailureLog();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        log.AddTo(builder.Logging);
        builder.Services.AddOptions<Settings>().Validate(_ => false, "Never valid.").ValidateOnStart();
        using var host = builder.Build();

        var start = () => host.StartAsync(TestContext.Current.CancellationToken);

        var thrown = (await start.Should().ThrowExactlyAsync<OptionsValidationException>()).Which;
        log.Exception.Should().BeSameAs(thrown);
    }

    private sealed class Settings;
}
