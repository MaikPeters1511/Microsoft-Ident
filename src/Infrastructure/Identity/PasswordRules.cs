using Microsoft.AspNetCore.Identity;

namespace App.Infrastructure.Identity;

internal static class PasswordRules
{
    private const int MaxLength = 128; // begrenzt die Hash-Last je Anfrage

    public static async Task<IReadOnlyList<string>> ValidateAsync(UserManager<ApplicationUser> users, string password)
    {
        if (password.Length > MaxLength) return ["password.invalid"];

        var codes = new HashSet<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, new ApplicationUser(), password);
            foreach (var error in result.Errors)
                codes.Add(error.Code == nameof(IdentityErrorDescriber.PasswordTooShort)
                    ? "password.tooShort"
                    : "password.invalid");
        }
        return [.. codes];
    }
}
