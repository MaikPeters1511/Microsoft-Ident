using App.Application.Abstractions;
using App.Application.Features.Mail;

namespace App.Infrastructure.Identity;

public sealed class MessageHistory(AppDbContext database) : IMessageHistory
{
    public async Task RecordAsync(string accountId, AccountMailKind kind, DateTimeOffset at)
    {
        database.MessageHistory.Add(new() { AccountId = accountId, Kind = (int)kind, At = at });
        await database.SaveChangesAsync();
    }
}
