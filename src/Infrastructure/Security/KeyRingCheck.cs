using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Hosting;

namespace App.Infrastructure.Security;

/// <summary>
/// Data Protection legt bei nicht lesbaren Schlüsseln stillschweigend neue an; 2FA-Schlüssel wären dann verloren.
/// Deshalb vor allen anderen Diensten jeden vorhandenen Schlüssel lesen.
/// </summary>
public sealed class KeyRingCheck(IKeyManager keys) : IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        try
        {
            foreach (var key in keys.GetAllKeys()) _ = key.Descriptor;
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException($"{KeyEncryption.CertificateSetting} passt nicht zu den vorhandenen "
                + $"Schlüsseln. Frühere Zertifikate gehören in {KeyEncryption.PreviousSetting}.");
        }
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
