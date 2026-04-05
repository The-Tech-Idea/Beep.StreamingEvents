using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Microsoft.AspNetCore.Identity;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Services;

/// <summary>
/// Thin wrapper over <see cref="IPasswordHasher{TUser}"/> to make it injectable/mockable.
/// Uses PBKDF2-HMAC-SHA512 (ASP.NET Core Identity format V3, 210,000 iterations).
/// </summary>
public sealed class AdminPasswordHasher
{
    private readonly IPasswordHasher<AdminUser> _inner;

    public AdminPasswordHasher(IPasswordHasher<AdminUser> inner) => _inner = inner;

    /// <summary>Hashes a plain-text password. Never store the plain-text value.</summary>
    public string Hash(AdminUser user, string plainText)
        => _inner.HashPassword(user, plainText);

    /// <summary>Returns true if the plain-text matches the stored hash.</summary>
    public bool Verify(AdminUser user, string storedHash, string plainText)
        => _inner.VerifyHashedPassword(user, storedHash, plainText) != PasswordVerificationResult.Failed;

    /// <summary>
    /// Returns true if the password satisfies minimum complexity rules.
    /// Rules: 10–128 chars, upper + lower + digit + special char.
    /// </summary>
    public static bool MeetsPolicy(string password, out string[] errors)
    {
        var errs = new List<string>();
        if (password.Length < 10)         errs.Add("Must be at least 10 characters.");
        if (password.Length > 128)        errs.Add("Must be at most 128 characters.");
        if (!password.Any(char.IsUpper))  errs.Add("Must contain at least one uppercase letter.");
        if (!password.Any(char.IsLower))  errs.Add("Must contain at least one lowercase letter.");
        if (!password.Any(char.IsDigit))  errs.Add("Must contain at least one digit.");
        if (password.All(c => char.IsLetterOrDigit(c))) errs.Add("Must contain at least one special character.");
        errors = [.. errs];
        return errs.Count == 0;
    }
}
