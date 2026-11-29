using ChessAscent.Api.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Accounts;

/// <summary>
/// Identity's store of accounts in <see cref="AppDbContext"/>: the store
/// <c>AddEntityFrameworkStores</c> would register for this context, which
/// also reports an account the database's unique index refuses as Identity's
/// own duplicate user name.
/// </summary>
/// <remarks>
/// The email is also the user name (see the accounts endpoints), so the
/// database's unique index on the normalized user name keeps one account per
/// address. Two registrations for one email that arrive together can both
/// pass Identity's check for an existing account before either saves, and
/// then the index refuses the second insert. That is the same duplicate as
/// one Identity catches itself, so it is reported the same way, as a failed
/// <see cref="IdentityResult"/>, and the caller cannot tell the two apart.
/// </remarks>
internal sealed class AccountUserStore(AppDbContext context, IdentityErrorDescriber? describer = null)
    : UserOnlyStore<IdentityUser, AppDbContext, string, IdentityUserClaim<string>, IdentityUserLogin<string>, IdentityUserToken<string>>(
        context, describer)
{
    // The unique index Identity's model puts on the normalized user name,
    // which here is the normalized email.
    private const string UniqueUserNameIndex = "UserNameIndex";

    public override async Task<IdentityResult> CreateAsync(IdentityUser user, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.CreateAsync(user, cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, UniqueUserNameIndex))
        {
            // LEARN: `catch ... when (condition)` is an exception filter: the
            // block runs only if the condition holds, and otherwise the
            // exception carries on up the stack as if this catch were not
            // there, with its stack trace untouched. Java has no counterpart;
            // there you would catch, test and rethrow.
            return IdentityResult.Failed(ErrorDescriber.DuplicateUserName(user.UserName ?? string.Empty));
        }
    }
}
