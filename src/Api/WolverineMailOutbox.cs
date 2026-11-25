using App.Application.Abstractions;
using App.Application.Features.Mail;
using Wolverine;

namespace App.Api;

public sealed class WolverineMailOutbox(IMessageBus bus) : IMailOutbox
{
    public Task QueueAsync(AccountMail mail) => bus.PublishAsync(mail).AsTask();
}
