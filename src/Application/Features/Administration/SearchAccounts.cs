using App.Application.Abstractions;

namespace App.Application.Features.Administration;

public record SearchAccounts(string? Search, int? Page)
{
    public override string ToString() => nameof(SearchAccounts); // keine Inhalte in Logs
}

public static class SearchAccountsHandler
{
    private const int PageSize = 20;
    private const int MaxPage = 100_000; // schützt vor Überlauf beim Überspringen

    public static Task<AccountPage> Handle(SearchAccounts query, IAdministrationStore store)
    {
        var search = new string([.. (query.Search ?? "").Where(c => !char.IsControl(c))]).Trim();
        if (search.Length > 254) search = search[..254];
        return store.SearchAsync(search, Math.Clamp(query.Page ?? 1, 1, MaxPage), PageSize);
    }
}

public record GetAccountDetails(string AccountId)
{
    public override string ToString() => nameof(GetAccountDetails); // keine Inhalte in Logs
}

public static class GetAccountDetailsHandler
{
    public static Task<AccountDetails?> Handle(GetAccountDetails query, IAdministrationStore store) =>
        store.FindAsync(query.AccountId);
}
