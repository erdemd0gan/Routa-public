using Microsoft.AspNetCore.Identity;
using Routa.Models;
using System.Globalization;

namespace Routa.Services;

/// <summary>
/// Şifre hashleme ve doğrulama için ayrı servis.
/// BCrypt algoritması kullanarak şifreleri güvenli bir şekilde hashler.
/// Aynı zamanda şifre sıfırlama kodu kontrolünü içerir.
/// </summary>
public class PasswordService<TUser> : IPasswordHasher<TUser> where TUser : class
{
    public string HashPassword(TUser user, string password)
    {
        return BCrypt.Net.BCrypt.HashPassword(password);
    }

    public PasswordVerificationResult VerifyHashedPassword(TUser user, string hashedPassword, string providedPassword)
    {
        return BCrypt.Net.BCrypt.Verify(providedPassword, hashedPassword)
            ? PasswordVerificationResult.Success
            : PasswordVerificationResult.Failed;
    }

    public static bool IsResetCodeValid(string? storedValue, string providedCode)
    {
        if (string.IsNullOrWhiteSpace(storedValue)) return false;
        var parts = storedValue.Split(':', 2);
        if (parts.Length != 2) return false;
        var code = parts[0];
        if (!DateTime.TryParse(parts[1], null, DateTimeStyles.RoundtripKind, out var expiresAt)) return false;
        return DateTime.UtcNow <= expiresAt && string.Equals(code, providedCode, StringComparison.Ordinal);
    }
}
