using App.Application.Abstractions;

namespace App.Application.Features.Account;

/// <summary>AccountId stammt aus der Sitzung, nie aus der Anfrage: Exportiert wird nur das eigene Konto.</summary>
public record ExportAccount(string AccountId)
{
    public override string ToString() => nameof(ExportAccount); // keine Kennungen in Logs
}

public static class ExportAccountHandler
{
    public static Task<AccountExportDocument?> Handle(ExportAccount query, IAccountExport export, TimeProvider time) =>
        export.BuildAsync(query.AccountId, time.GetUtcNow());
}
