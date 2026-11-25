namespace App.Domain.Accounts;

public enum AdminAction { GrantAdministrator, RevokeAdministrator, Block, Unblock, ResetTwoFactor, ResendConfirmation }

public record AdminTarget(bool Confirmed, bool IsAdministrator, bool Blocked, bool TwoFactorEnabled, bool LockedOut);

public enum AdminDecision { Apply, Unchanged, Self, Unconfirmed, NotApplicable }

public static class AdministrationRules
{
    // Zusammen mit der Pflicht, dass der Handelnde aktiver Administrator ist, bleibt so immer einer übrig.
    public static AdminDecision Decide(AdminAction action, AdminTarget target, bool self) => action switch
    {
        AdminAction.RevokeAdministrator or AdminAction.Block or AdminAction.ResetTwoFactor when self =>
            AdminDecision.Self,
        AdminAction.GrantAdministrator when !target.Confirmed => AdminDecision.Unconfirmed,
        AdminAction.GrantAdministrator => ApplyIf(!target.IsAdministrator),
        AdminAction.RevokeAdministrator => ApplyIf(target.IsAdministrator),
        AdminAction.Block => ApplyIf(!target.Blocked),
        AdminAction.Unblock => ApplyIf(target.Blocked || target.LockedOut),
        AdminAction.ResetTwoFactor => ApplyIf(target.TwoFactorEnabled),
        AdminAction.ResendConfirmation =>
            target.Confirmed ? AdminDecision.NotApplicable : AdminDecision.Apply,
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static AdminDecision ApplyIf(bool changes) => changes ? AdminDecision.Apply : AdminDecision.Unchanged;
}
