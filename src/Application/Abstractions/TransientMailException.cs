namespace App.Application.Abstractions;

/// <summary>Die Zustellung ist gerade gescheitert, ein späterer Versuch kann gelingen.</summary>
public sealed class TransientMailException(Exception inner)
    : Exception("Zustellung vorübergehend fehlgeschlagen.", inner);
