using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Domain;

public sealed class PasswordResetToken
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public bool IsUsed { get; private set; }
    public DateTime? UsedAt { get; private set; }

    public bool IsValid => !IsUsed && ExpiresAt > DateTime.UtcNow;

    public Result Verify()
    {
        if (IsUsed)
            return new ValidationError("Token", "Invalid or expired reset token.");
        if (ExpiresAt <= DateTime.UtcNow)
            return new ValidationError("Token", "Invalid or expired reset token.");
        return Result.Success();
    }

    private PasswordResetToken() { }

    public static PasswordResetToken Create(Guid userId, string tokenHash, DateTime expiresAt)
    {
        return new PasswordResetToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = DateTime.UtcNow,
            IsUsed = false,
        };
    }

    public void MarkAsUsed()
    {
        IsUsed = true;
        UsedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Rehydrates the aggregate from persistence. Dapper cannot use the
    /// private parameterless constructor, so the repository maps a row DTO
    /// through this factory.
    /// </summary>
    public static PasswordResetToken Rehydrate(
        Guid id,
        Guid userId,
        string tokenHash,
        DateTime expiresAt,
        DateTime createdAt,
        bool isUsed,
        DateTime? usedAt)
    {
        return new PasswordResetToken
        {
            Id = id,
            UserId = userId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = createdAt,
            IsUsed = isUsed,
            UsedAt = usedAt,
        };
    }
}
