using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Domain.Accounts;

namespace App.Application.Features.Passkeys;

public record CreatePasskeyOptions(string AccountId)
{
    public override string ToString() => nameof(CreatePasskeyOptions); // keine Inhalte in Logs
}

public static class CreatePasskeyOptionsHandler
{
    /// <summary>null, wenn das Limit erreicht ist.</summary>
    public static async Task<string?> Handle(CreatePasskeyOptions command, IPasskeyService passkeys) =>
        PasskeyLimit.CanAdd((await passkeys.ListAsync(command.AccountId)).Count)
            ? await passkeys.CreationOptionsAsync(command.AccountId)
            : null;
}

public record RegisterPasskey(string AccountId, string? CredentialJson)
{
    public override string ToString() => nameof(RegisterPasskey); // keine Inhalte in Logs
}

public enum RegisterPasskeyStatus { Added, Invalid, LimitReached }

public static class RegisterPasskeyHandler
{
    public static async Task<RegisterPasskeyStatus> Handle(RegisterPasskey command, IAccountDirectory accounts,
        ICredentialService credentials, IPasskeyService passkeys, IMailOutbox outbox)
    {
        if (!PasskeyInput.IsPlausible(command.CredentialJson)
            || await accounts.FindByIdAsync(command.AccountId) is not { Confirmed: true } account)
            return RegisterPasskeyStatus.Invalid;

        // Exklusiv, damit parallele Registrierungen das Limit nicht überschreiten.
        var status = await credentials.ExclusiveAsync(account, async () =>
        {
            var existing = await passkeys.ListAsync(account.Id);
            if (!PasskeyLimit.CanAdd(existing.Count)) return RegisterPasskeyStatus.LimitReached;

            var verified = await passkeys.VerifyRegistrationAsync(account.Id, command.CredentialJson!);
            if (verified is null) return RegisterPasskeyStatus.Invalid;

            await passkeys.AddAsync(account.Id, verified, DefaultName(existing));
            return RegisterPasskeyStatus.Added;
        });

        if (status == RegisterPasskeyStatus.Added)
            await outbox.QueueAsync(new(AccountMailKind.PasskeyAdded, account.Email, account.Language.Code, null));
        return status;
    }

    private static PasskeyName DefaultName(IReadOnlyList<PasskeyInfo> existing)
    {
        var taken = existing.Select(p => p.Name).ToHashSet();
        var number = Enumerable.Range(1, existing.Count + 1).First(i => !taken.Contains($"Passkey {i}"));
        return PasskeyName.TryCreate($"Passkey {number}", out var name)
            ? name
            : throw new InvalidOperationException("Standardname ist ungültig.");
    }
}
