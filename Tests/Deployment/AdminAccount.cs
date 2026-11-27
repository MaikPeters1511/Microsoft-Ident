using App.Specs.Support;

namespace App.Deployment.Tests;

/// <summary>Der erste Administrator der gemeinsamen Zusammenstellung, mit 2FA als zweitem Faktor.</summary>
public sealed class AdminAccount
{
    public const string Address = "admin-test@example.test";
    private static readonly Lazy<Task<AdminAccount>> Shared = new(CreateAsync);
    public static Task<AdminAccount> GetAsync() => Shared.Value;

    private readonly string _key;
    private long _used;

    private AdminAccount(string key, long used) => (_key, _used) = (key, used);

    /// <summary>Jeder Code gilt nur einmal; die Anwendung nimmt höchstens das nächste Zeitfenster an.</summary>
    public async Task<string> NextCodeAsync()
    {
        var next = Math.Max(_used + 1, Totp.Window());
        while (next > Totp.Window() + 1) await Task.Delay(1000);
        _used = next;
        return Totp.CodeAt(_key, next);
    }

    public async Task<Visitor> SignInAsync(Stack stack)
    {
        var visitor = new Visitor(stack);
        (await visitor.SignInAsync(Address)).EnsureSuccessStatusCode();
        (await visitor.PostAsync("/api/auth/login/two-factor", new { code = await NextCodeAsync() }))
            .EnsureSuccessStatusCode();
        return visitor;
    }

    private static async Task<AdminAccount> CreateAsync()
    {
        var stack = await Stack.GetAsync();
        using var visitor = new Visitor(stack);
        await visitor.CreateAccountAsync(Address);
        (await visitor.SignInAsync(Address)).EnsureSuccessStatusCode();
        var setup = await Visitor.JsonAsync(await visitor.PostAsync("/api/auth/two-factor/setup", new { }));
        var key = setup.GetProperty("sharedKey").GetString()!;
        var used = Totp.Window();
        (await visitor.PostAsync("/api/auth/two-factor/enable", new { code = Totp.CodeAt(key, used) }))
            .EnsureSuccessStatusCode();
        // Die Rolle entsteht nur beim Start.
        await stack.RecreateApiAsync(new Dictionary<string, string> { ["ADMIN_INITIAL_EMAIL"] = Address });
        await stack.RecreateApiAsync();
        return new(key, used);
    }
}
