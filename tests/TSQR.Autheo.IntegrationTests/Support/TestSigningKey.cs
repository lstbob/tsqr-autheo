using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TSQR.Autheo.IntegrationTests;

public sealed class TestSigningKey
{
    public const string DefaultKeyId = "tsqr-autheo-test-v1";

    private readonly RSA _rsa = RSA.Create(2048);

    public TestSigningKey(string keyId = DefaultKeyId)
    {
        KeyId = keyId;
        PrivateKeyBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(_rsa.ExportPkcs8PrivateKeyPem()));
        PublicKeyBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(_rsa.ExportSubjectPublicKeyInfoPem()));
        RsaSecurityKey = new RsaSecurityKey(_rsa) { KeyId = keyId };
    }

    public string KeyId { get; }
    public string PrivateKeyBase64 { get; }
    public string PublicKeyBase64 { get; }
    public RsaSecurityKey RsaSecurityKey { get; }
}
