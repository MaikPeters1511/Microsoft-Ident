namespace App.Domain.Accounts;

public enum AdminAction { GrantAdministrator, RevokeAdministrator, Block, Unblock, ResetTwoFactor, ResendConfirmation }

public record AdminTarget(bool Confirmed, bool IsAdministrator, bool Blocked, bool TwoFactorEnabled, bool LockedOut,
    bool HasPasskey = false);

public enum AdminDecision { Apply, Unchanged, Self, Unconfirmed, NotApplicable, NoStrongFactor, TargetLastFactor }

public static class AdministrationRules
{
    // Zusammen mit der Pflicht, dass der Handelnde aktiver Administrator ist, bleibt so immer einer übrig.
    public static AdminDecision Decide(AdminAction action, AdminTarget target, bool self) => action switch
    {
        AdminAction.RevokeAdministrator or AdminAction.Block or AdminAction.ResetTwoFactor when self =>
            AdminDecision.Self,
        AdminAction.GrantAdministrator when !target.Confirmed => AdminDecision.Unconfirmed,
        // Ein Administrator ohne zweiten Faktor wäre nur durch sein Passwort geschützt.
        AdminAction.GrantAdministrator when target.IsAdministrator => AdminDecision.Unchanged,
        AdminAction.GrantAdministrator when !(target.TwoFactorEnabled || target.HasPasskey) =>
            AdminDecision.NoStrongFactor,
        AdminAction.GrantAdministrator => AdminDecision.Apply,
        AdminAction.RevokeAdministrator => ApplyIf(target.IsAdministrator),
        AdminAction.Block => ApplyIf(!target.Blocked),
        AdminAction.Unblock => ApplyIf(target.Blocked || target.LockedOut),
        AdminAction.ResetTwoFactor when target is { IsAdministrator: true, TwoFactorEnabled: true, HasPasskey: false } =>
            AdminDecision.TargetLastFactor,
        AdminAction.ResetTwoFactor => ApplyIf(target.TwoFactorEnabled),
        AdminAction.ResendConfirmation =>
            target.Confirmed ? AdminDecision.NotApplicable : AdminDecision.Apply,
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static AdminDecision ApplyIf(bool changes) => changes ? AdminDecision.Apply : AdminDecision.Unchanged;
}
