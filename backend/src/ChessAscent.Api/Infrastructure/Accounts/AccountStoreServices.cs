using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ChessAscent.Api.Infrastructure.Accounts;

public static class AccountStoreServices
{
    /// <summary>
    /// Registers where ASP.NET Core Identity keeps accounts:
    /// <see cref="AccountUserStore"/>, on the API's database. Identity
    /// itself, the session cookie and authorization are registered with the
    /// accounts endpoints.
    /// </summary>
    public static IServiceCollection AddAccountStore(this IServiceCollection services)
    {
        // Scoped, because it uses the request's AppDbContext. This is the one
        // registration AddEntityFrameworkStores<AppDbContext>() would make for
        // an application without roles, with the store that reports the
        // database's refusal of a duplicate in its place.
        services.TryAddScoped<IUserStore<IdentityUser>, AccountUserStore>();
        return services;
    }
}
