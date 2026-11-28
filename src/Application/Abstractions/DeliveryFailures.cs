namespace App.Application.Abstractions;

/// <summary>Der Mailserver lehnt die Nachricht oder ihren Empfänger endgültig ab.</summary>
public sealed class MailRejectedException(int status, Exception inner)
    : Exception($"Mailserver lehnt ab ({status}).", inner);

// Die Meldungen der beiden folgenden Ausnahmen werden gespeichert. Sie enthalten nie Texte von außen.

/// <summary>Zustellung endgültig gescheitert.</summary>
public sealed class DeliveryFailedException(string reason, Exception inner)
    : Exception($"Zustellung gescheitert: {reason}.", inner);

/// <summary>Zustellung gerade gescheitert; ein späterer Versuch folgt.</summary>
public sealed class DeliveryDeferredException(Exception inner)
    : Exception($"Zustellung verschoben: {inner.GetType().Name}.", inner);
