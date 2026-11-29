using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Infrastructure.Accounts;

public static class AccountStoreServices
{
    /// <summary>
    /// Registers where ASP.NET Core Identity keeps accounts:
    /// <see cref="AccountUserStore"/>, on the API's database. Identity
    /// itself, the session cookie and authorization are registered by
    /// AddAccounts, in Web/Accounts.
    /// </summary>
    public static IServiceCollection AddAccountStore(this IServiceCollection services)
    {
        // Scoped, because it uses the request's AppDbContext. This is the one
        // registration AddEntityFrameworkStores<AppDbContext>() would make for
        // an application without roles, with the store that reports the
        // database's refusal of a duplicate in its place. AddScoped rather
        // than TryAdd, so that this store is the one resolved even if another
        // was registered before it.
        services.AddScoped<IUserStore<IdentityUser>, AccountUserStore>();
        return services;
    }
}
