namespace Fetih.Account.Database.Repositories;

using System.Text;
using Fetih.Account.Database.Models;
using Fetih.Core.Logging;
using Fetih.Network.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

public static class AccountsRepository
{
    public static async Task<DbAccount> FindAsync(string username)
    {
        using var db = new ServerDbContext();
        return await db.Accounts.Include(x => x.Authority)
            .Include(x => x.Status)
            .Where(x => x.Email == username)
            .SingleOrDefaultAsync();
    }

    public static async Task<(DbAccount Account, string Error)> CreateAsync(
        string username, string password, string ipAddress = null)
    {
        username = username?.Trim().ToLowerInvariant();
        string error = AccountRules.CheckUsername(username)
            ?? AccountRules.CheckPassword(password);
        if (error == null)
        {
            using var db = new ServerDbContext();
            if (await db.Accounts.AnyAsync(x => x.Email == username))
                error = "username_taken";
            else
            {
                var account = new DbAccount
                {
                    Email = username,
                    AuthorityID = 1,
                    StatusID = 1,
                    IPAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress.Trim(),
                    Registered = DateTime.UtcNow
                };
                SetPassword(account, password);
                db.Accounts.Add(account);
                try
                {
                    await db.SaveChangesAsync();
                    LogEvents.For(typeof(AccountsRepository), LogEvents.AccountCreated)
                        .Information("Account {Username} created (account {AccountId}) from {IPAddress}",
                            username, account.AccountID, account.IPAddress ?? "cli");
                    return (account, null);
                }
                catch (DbUpdateException e) when (IsDuplicateKey(e))
                {
                    // Another request created the same name since the check above
                    error = "username_taken";
                }
            }
        }

        LogEvents.For(typeof(AccountsRepository), LogEvents.AccountCreateFailed)
            .Warning("Account {Username} not created: {Reason}", username, error);
        return (null, error);
    }

    public static async Task RecordLoginAsync(uint accountId, string ipAddress)
    {
        if (accountId == 0 || string.IsNullOrWhiteSpace(ipAddress))
            return;
        try
        {
            using var db = new ServerDbContext();
            db.Logins.Add(new DbLogin
            {
                AccountID = accountId,
                Timestamp = DateTime.UtcNow,
                IPAddress = ipAddress.Trim(),
            });
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two logins in the same timestamp tick for the same account
        }
    }

    // Creates the initial authority-5 admin account if it does not exist yet; never modifies an existing account.
    public static async Task<bool> EnsureFirstAdminAsync(string username, string password)
    {
        using var db = new ServerDbContext();
        return await EnsureFirstAdminAsync(db, username, password);
    }

    internal static async Task<bool> EnsureFirstAdminAsync(
        ServerDbContext db, string username, string password)
    {
        username = username?.Trim().ToLowerInvariant();
        string error = AccountRules.CheckUsername(username)
            ?? AccountRules.CheckPassword(password);
        if (error != null)
        {
            LogEvents.For(typeof(AccountsRepository), LogEvents.AccountCreateFailed)
                .Warning("First admin {Username} skipped: {Reason}", username, error);
            return false;
        }

        if (await db.Accounts.AnyAsync(x => x.Email == username))
            return false;

        var account = new DbAccount
        {
            Email = username,
            AuthorityID = 5,
            StatusID = 1,
            Registered = DateTime.UtcNow
        };
        SetPassword(account, password);
        db.Accounts.Add(account);
        try
        {
            await db.SaveChangesAsync();
            LogEvents.For(typeof(AccountsRepository), LogEvents.AccountCreated)
                .Information("First admin {Username} created (account {AccountId})",
                    username, account.AccountID);
            return true;
        }
        catch (DbUpdateException e) when (IsDuplicateKey(e))
        {
            return false;
        }
    }

    public static async Task<string> SetPasswordAsync(string username, string password)
    {
        if (AccountRules.CheckPassword(password) is string error)
            return error;

        using var db = new ServerDbContext();
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.Email == username);
        if (account == null)
            return "unknown_account";

        SetPassword(account, password);
        await db.SaveChangesAsync();
        return null;
    }

    public static void SetPassword(DbAccount account, string password)
    {
        var salt = Srp6.CreateSalt();
        account.SrpSalt = Convert.ToHexString(salt);
        account.SrpVerifier = Convert.ToHexString(
            Srp6.ComputeVerifier(salt, Encoding.Latin1.GetBytes(password)));
    }

    public static Srp6 BeginLogin(DbAccount account)
    {
        if (string.IsNullOrEmpty(account.SrpSalt) || string.IsNullOrEmpty(account.SrpVerifier))
            return null;
        return new Srp6(
            Convert.FromHexString(account.SrpSalt),
            Convert.FromHexString(account.SrpVerifier));
    }

    internal static bool IsDuplicateKey(DbUpdateException e) =>
        e.InnerException is SqliteException { SqliteErrorCode: 19 };
}
