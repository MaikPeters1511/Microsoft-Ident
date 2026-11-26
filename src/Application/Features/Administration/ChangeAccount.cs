using App.Application.Abstractions;
using App.Application.Features.Mail;
using App.Application.Features.Registration;
using App.Domain.Accounts;

namespace App.Application.Features.Administration;

/// <summary>ActorId stammt aus der Sitzung, nie aus der Anfrage.</summary>
public record ChangeAccount(string ActorId, string TargetId, AdminAction Action)
{
    public override string ToString() => nameof(ChangeAccount); // keine Inhalte in Logs
}

public enum ChangeAccountStatus
{
    Done, NotFound, NotAdministrator, Self, Unconfirmed, NotApplicable, NoStrongFactor, TargetLastFactor,
}

public static class ChangeAccountHandler
{
    public static async Task<ChangeAccountStatus> Handle(ChangeAccount command, IAdministrationStore store,
        IAccountDirectory accounts, ISecondFactorService factor, IPasskeyService passkeys, IMailOutbox outbox, PublicUrl url)
    {
        var (status, applied) = await store.ExclusiveAsync(command.TargetId, () => ApplyAsync(command, store, factor));
        if (!applied) return status;

        // Erst nach der Transaktion: Eine zurückgerollte Änderung darf nicht angekündigt werden.
        var account = await accounts.FindByIdAsync(command.TargetId)
            ?? throw new InvalidOperationException("Konto nicht gefunden.");
        if (command.Action == AdminAction.ResendConfirmation)
            await ConfirmationMail.QueueAsync(account, accounts, outbox, url);
        else
        {
            var signInFactors = command.Action == AdminAction.GrantAdministrator
                ? new SignInFactors([.. (await passkeys.ListAsync(account.Id)).Select(p => p.CreatedAt)], account.TwoFactorEnabled)
                : null;
            await outbox.QueueAsync(new(MailFor(command.Action), account.Email, account.Language.Code, null, signInFactors));
        }
        return status;
    }

    private static async Task<(ChangeAccountStatus, bool Applied)> ApplyAsync(
        ChangeAccount command, IAdministrationStore store, ISecondFactorService factor)
    {
        // Innerhalb der Sperre erneut: Der Handelnde kann seine Rolle gerade verloren haben.
        if (!await store.IsActiveAdministratorAsync(command.ActorId))
            return (ChangeAccountStatus.NotAdministrator, false);
        if (await store.FindAsync(command.TargetId) is not { } target)
            return (ChangeAccountStatus.NotFound, false);

        var decision = AdministrationRules.Decide(command.Action,
            new(target.Confirmed, target.Roles.Contains(AccountRoles.Administrator), target.BlockedAt is not null,
                target.TwoFactorEnabled, target.LockedOutUntil is not null, HasPasskey: target.PasskeyCount > 0),
            self: command.ActorId == command.TargetId);
        switch (decision)
        {
            case AdminDecision.Unchanged: return (ChangeAccountStatus.Done, false);
            case AdminDecision.Self: return (ChangeAccountStatus.Self, false);
            case AdminDecision.Unconfirmed: return (ChangeAccountStatus.Unconfirmed, false);
            case AdminDecision.NotApplicable: return (ChangeAccountStatus.NotApplicable, false);
            case AdminDecision.NoStrongFactor: return (ChangeAccountStatus.NoStrongFactor, false);
            case AdminDecision.TargetLastFactor: return (ChangeAccountStatus.TargetLastFactor, false);
            case AdminDecision.Apply: break;
            default: throw new InvalidOperationException($"Unbekannte Entscheidung {decision}.");
        }

        await (command.Action switch
        {
            AdminAction.GrantAdministrator => store.GrantAdministratorAsync(command.TargetId),
            AdminAction.RevokeAdministrator => store.RevokeAdministratorAsync(command.TargetId),
            AdminAction.Block => store.BlockAsync(command.TargetId),
            AdminAction.Unblock => store.UnblockAsync(command.TargetId),
            AdminAction.ResetTwoFactor => factor.DisableAsync(command.TargetId), // ändert den Security Stamp
            AdminAction.ResendConfirmation => Task.CompletedTask,
            _ => throw new InvalidOperationException($"Unbekannte Aktion {command.Action}."),
        });
        await store.RecordAsync(command.ActorId, command.TargetId, command.Action);
        return (ChangeAccountStatus.Done, true);
    }

    private static AccountMailKind MailFor(AdminAction action) => action switch
    {
        AdminAction.GrantAdministrator => AccountMailKind.AdministratorGranted,
        AdminAction.RevokeAdministrator => AccountMailKind.AdministratorRevoked,
        AdminAction.Block => AccountMailKind.AccountBlocked,
        AdminAction.Unblock => AccountMailKind.AccountUnblocked,
        AdminAction.ResetTwoFactor => AccountMailKind.TwoFactorReset,
        _ => throw new InvalidOperationException($"Keine Nachricht für {action}."),
    };
}
