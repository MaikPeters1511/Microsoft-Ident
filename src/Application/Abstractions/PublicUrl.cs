namespace App.Application.Abstractions;

/// <summary>Basis für Links in Nachrichten. Nie aus dem Host-Header ableiten.</summary>
public record PublicUrl(Uri Value);
