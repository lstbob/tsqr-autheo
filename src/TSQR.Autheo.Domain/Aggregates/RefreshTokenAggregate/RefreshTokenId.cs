namespace TSQR.Autheo.Domain;

public readonly struct RefreshTokenId : IEquatable<RefreshTokenId>
{
    public Guid Value { get; }
    public RefreshTokenId(Guid value) => Value = value;
    public bool Equals(RefreshTokenId other) => Value == other.Value;
    public override bool Equals(object? obj) => obj is RefreshTokenId id && Equals(id);
    public override int GetHashCode() => Value.GetHashCode();
    public override string ToString() => Value.ToString();
    public static bool operator ==(RefreshTokenId l, RefreshTokenId r) => l.Equals(r);
    public static bool operator !=(RefreshTokenId l, RefreshTokenId r) => !l.Equals(r);
    public static implicit operator Guid(RefreshTokenId id) => id.Value;
}