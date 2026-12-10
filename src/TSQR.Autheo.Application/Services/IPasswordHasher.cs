using System.Security.Cryptography;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;

namespace TSQR.Autheo.Application.Services;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string storedHash);
    bool NeedsRehash(string storedHash);
    string DummyHash { get; }
}

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    public const int DefaultIterations = 600_000;

    private readonly int _iterations;
    private readonly string _dummyHash;

    public Pbkdf2PasswordHasher(int iterations = DefaultIterations)
    {
        _iterations = iterations;
        _dummyHash = Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    }

    public string DummyHash => _dummyHash;

    public bool NeedsRehash(string storedHash)
    {
        var parts = (storedHash ?? "").Split('.', 3);
        return parts.Length != 3 || !int.TryParse(parts[0], out var iter) || iter < _iterations;
    }

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = KeyDerivation.Pbkdf2(password, salt, KeyDerivationPrf.HMACSHA256, _iterations, HashSize);
        return $"{_iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(storedHash))
            return false;
        var parts = storedHash.Split('.', 3);
        if (parts.Length != 3 || !int.TryParse(parts[0], out var iter))
            return false;
        byte[] salt, expected;
        try
        {
            salt = Convert.FromBase64String(parts[1]);
            expected = Convert.FromBase64String(parts[2]);
        }
        catch
        {
            return false;
        }
        var actual = KeyDerivation.Pbkdf2(password, salt, KeyDerivationPrf.HMACSHA256, iter, expected.Length);
        if (iter > 0 && iter < _iterations)
            KeyDerivation.Pbkdf2(password, salt, KeyDerivationPrf.HMACSHA256, _iterations - iter, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}