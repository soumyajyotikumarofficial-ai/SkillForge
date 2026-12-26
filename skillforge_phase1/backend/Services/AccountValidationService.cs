using SkillForge.Data;

namespace SkillForge.Services;

public static class AccountValidationService
{
    public static string NormalizeEmail(string? email)
    {
        return (email ?? string.Empty).Trim();
    }

    public static string NormalizeUsername(string? username)
    {
        return (username ?? string.Empty).Trim();
    }

    public static bool IsEmailTaken(SkillForgeDbContext dbContext, string? email)
    {
        var normalizedEmail = NormalizeEmail(email).ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(normalizedEmail))
        {
            return true;
        }

        return dbContext.AccountCredentials.Any(c => c.Email.ToLower() == normalizedEmail)
            || dbContext.Users.Any(u => u.Email.ToLower() == normalizedEmail)
            || dbContext.Recruiters.Any(r => r.Email.ToLower() == normalizedEmail);
    }

    public static bool IsUsernameTaken(SkillForgeDbContext dbContext, string? username)
    {
        var normalizedUsername = NormalizeUsername(username).ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(normalizedUsername))
        {
            return true;
        }

        return dbContext.AccountCredentials.Any(c => c.Username.ToLower() == normalizedUsername)
            || dbContext.Users.Any(u => u.Username.ToLower() == normalizedUsername);
    }
}
