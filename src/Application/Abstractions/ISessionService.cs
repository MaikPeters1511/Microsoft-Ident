namespace App.Application.Abstractions;

public interface ISessionService
{
    Task StartAsync(string accountId);

    Task EndAsync();
}
