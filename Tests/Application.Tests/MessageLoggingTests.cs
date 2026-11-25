using System.Reflection;
using App.Application.Features.Registration;

namespace App.Application.Tests;

/// <summary>
/// Scheitert ein Handler, schreibt Wolverine die Nachricht ins Log. Die Standardausgabe eines records
/// enthielte dann Passwörter, Codes, Passkey-Antworten, Links und Adressen im Klartext.
/// </summary>
public class MessageLoggingTests
{
    private const string Sentinel = "streng-geheim-7f3a";

    // Jede Nachricht ist der erste Parameter eines Handlers. So ist auch jede künftige erfasst.
    private static IEnumerable<Type> MessageTypes() => typeof(RegisterAccount).Assembly.GetTypes()
        .Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal))
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == "Handle"))
        .Select(m => m.GetParameters()[0].ParameterType)
        .Distinct();

    private static object Filled(Type type)
    {
        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var arguments = constructor.GetParameters().Select(p =>
            p.ParameterType == typeof(string) ? Sentinel
            : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
        return constructor.Invoke(arguments);
    }

    [Test]
    public async Task NoMessage_RevealsItsTextContent_WhenWrittenToALog()
    {
        var types = MessageTypes().ToList();

        var revealing = types.Where(t => Filled(t).ToString()!.Contains(Sentinel)).Select(t => t.Name).Order();

        await Assert.That(types.Count).IsGreaterThan(25);
        await Assert.That(string.Join(", ", revealing)).IsEqualTo("");
    }
}
