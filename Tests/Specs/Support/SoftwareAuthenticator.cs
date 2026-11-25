using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace App.Specs.Support;

/// <summary>Minimaler WebAuthn-Authenticator (ES256, Attestation "none") nur für Tests.</summary>
public sealed class SoftwareAuthenticator : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private byte[] _userHandle = [];
    public byte[] CredentialId { get; } = RandomNumberGenerator.GetBytes(32);
    private uint _signCount;
    /// <summary>false wie bei vielen synchronisierten Passkeys: Der Signaturzähler bleibt 0.</summary>
    public bool HasCounter { get; set; } = true;
    public bool UserVerified { get; set; } = true;

    public string Create(string optionsJson, string origin)
    {
        var options = JsonNode.Parse(optionsJson)!;
        var rpId = options["rp"]!["id"]!.GetValue<string>();
        _userHandle = Decode(options["user"]!["id"]!.GetValue<string>());
        var p = _key.ExportParameters(false).Q;
        // COSE_Key: kty=EC2, alg=ES256, crv=P-256, x, y
        var cose = Concat([0xA5, 0x01, 0x02, 0x03, 0x26, 0x20, 0x01, 0x21], Bytes(p.X!), [0x22], Bytes(p.Y!));
        var attested = Concat(new byte[16], [0, (byte)CredentialId.Length], CredentialId, cose);
        var authData = AuthData(rpId, 0x40, attested);
        var attestation = Concat([0xA3], Text("fmt"), Text("none"), Text("attStmt"), [0xA0], Text("authData"), Bytes(authData));
        return Credential(new JsonObject
        {
            ["clientDataJSON"] = Encode(ClientData("webauthn.create", options, origin)),
            ["attestationObject"] = Encode(attestation),
            ["transports"] = new JsonArray("internal"),
        });
    }

    public string Get(string optionsJson, string origin, string rpId)
    {
        var options = JsonNode.Parse(optionsJson)!;
        var clientData = ClientData("webauthn.get", options, origin);
        if (HasCounter) _signCount++;
        var authData = AuthData(rpId, 0, []);
        var signature = _key.SignData(Concat(authData, SHA256.HashData(clientData)), HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);
        return Credential(new JsonObject
        {
            ["clientDataJSON"] = Encode(clientData),
            ["authenticatorData"] = Encode(authData),
            ["signature"] = Encode(signature),
            ["userHandle"] = Encode(_userHandle),
        });
    }

    private string Credential(JsonObject response) => new JsonObject
    {
        ["id"] = Encode(CredentialId), ["rawId"] = Encode(CredentialId), ["type"] = "public-key",
        ["response"] = response, ["clientExtensionResults"] = new JsonObject(), ["authenticatorAttachment"] = "platform",
    }.ToJsonString();

    private byte[] AuthData(string rpId, byte extraFlags, byte[] rest)
    {
        var flags = (byte)(0x01 | (UserVerified ? 0x04 : 0) | extraFlags);
        var counter = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(counter, _signCount);
        return Concat(SHA256.HashData(Encoding.UTF8.GetBytes(rpId)), [flags], counter, rest);
    }

    private static byte[] ClientData(string type, JsonNode options, string origin) => JsonSerializer.SerializeToUtf8Bytes(
        new { type, challenge = options["challenge"]!.GetValue<string>(), origin, crossOrigin = false });

    // Gerade so viel CBOR, wie ein Attestation-Objekt braucht.
    private static byte[] Head(int major, int length) => length < 24 ? [(byte)(major << 5 | length)]
        : length < 256 ? [(byte)(major << 5 | 24), (byte)length] : [(byte)(major << 5 | 25), (byte)(length >> 8), (byte)length];
    private static byte[] Bytes(byte[] value) => Concat(Head(2, value.Length), value);
    private static byte[] Text(string value) => Concat(Head(3, value.Length), Encoding.UTF8.GetBytes(value));
    private static byte[] Concat(params byte[][] parts) => [.. parts.SelectMany(p => p)];
    private static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Decode(string value) => Convert.FromBase64String(
        value.Replace('-', '+').Replace('_', '/').PadRight((value.Length + 3) / 4 * 4, '='));

    public void Dispose() => _key.Dispose();
}
