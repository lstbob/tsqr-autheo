namespace TSQR.Autheo.Domain;

public readonly struct UserId : IEquatable<UserId>
{
    public Guid Value { get; }
    public UserId(Guid value) => Value = value;
    public bool Equals(UserId other) => Value == other.Value;
    public override bool Equals(object? obj) => obj is UserId id && Equals(id);
    public override int GetHashCode() => Value.GetHashCode();
    public override string ToString() => Value.ToString();
    public static bool operator ==(UserId l, UserId r) => l.Equals(r);
    public static bool operator !=(UserId l, UserId r) => !l.Equals(r);
    public static implicit operator Guid(UserId id) => id.Value;
}