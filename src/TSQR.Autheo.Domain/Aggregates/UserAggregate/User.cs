using System.Net.Mail;
using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Domain;

public sealed class User : Entity<UserId>, IAggregateRoot
{
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public RoleName Role { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsEmailConfirmed { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? LastLoginAt { get; private set; }
    public long RowVersion { get; private set; }

    private User() { }

    public static Result<User> Create(
        UserId id,
        string email,
        string passwordHash,
        string fullName,
        RoleName role,
        bool isActive = true,
        bool isEmailConfirmed = true,
        DateTime? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(email))
            return new ValidationError("Email", "Email must be provided.");
        email = email.Trim();
        if (email.Length > 200 || !MailAddress.TryCreate(email, out _))
            return new ValidationError("Email", "A valid email address is required.");
        if (string.IsNullOrWhiteSpace(passwordHash))
            return new ValidationError("PasswordHash", "Password hash must be provided.");
        if (string.IsNullOrWhiteSpace(fullName))
            return new ValidationError("FullName", "Full name must be provided.");
        if (!Enum.IsDefined(role))
            return new ValidationError("Role", "Unknown role.");

        var now = DateTime.UtcNow;
        return new User
        {
            Id = id,
            Email = email,
            PasswordHash = passwordHash,
            FullName = fullName,
            Role = role,
            IsActive = isActive,
            IsEmailConfirmed = isEmailConfirmed,
            CreatedAt = createdAt ?? now,
            UpdatedAt = now,
            LastLoginAt = null,
        };
    }

    /// <summary>
    /// Rehydrates a persisted user without re-running create invariants and
    /// without losing audit fields such as <see cref="UpdatedAt"/> and
    /// <see cref="LastLoginAt"/>.
    /// </summary>
    public static User Rehydrate(
        UserId id,
        string email,
        string passwordHash,
        string fullName,
        RoleName role,
        bool isActive,
        bool isEmailConfirmed,
        DateTime createdAt,
        DateTime updatedAt,
        DateTime? lastLoginAt,
        long rowVersion = 0)
        => new()
        {
            Id = id,
            Email = email,
            PasswordHash = passwordHash,
            FullName = fullName,
            Role = role,
            IsActive = isActive,
            IsEmailConfirmed = isEmailConfirmed,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            LastLoginAt = lastLoginAt,
            RowVersion = rowVersion,
        };

    public void SetRowVersion(long rowVersion) => RowVersion = rowVersion;

    public void RecordLogin(DateTime at) => LastLoginAt = at;

    public Result ChangePassword(string newHash)
    {
        if (string.IsNullOrWhiteSpace(newHash))
            return new ValidationError("PasswordHash", "Password hash must be provided.");

        PasswordHash = newHash;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public void Deactivate() { IsActive = false; UpdatedAt = DateTime.UtcNow; }
    public void Activate() { IsActive = true; UpdatedAt = DateTime.UtcNow; }
    public void ConfirmEmail() { IsEmailConfirmed = true; UpdatedAt = DateTime.UtcNow; }

    /// <summary>
    /// Changes the login email after the new address has been verified by the
    /// identity service. Making this method the only write path keeps email
    /// normalized and marks it confirmed.
    /// </summary>
    public Result ChangeEmail(string newEmail)
    {
        if (string.IsNullOrWhiteSpace(newEmail))
            return new ValidationError("NewEmail", "Email must be provided.");

        var normalized = newEmail.Trim().ToLowerInvariant();
        if (normalized.Length > 200 || !MailAddress.TryCreate(normalized, out _))
            return new ValidationError("NewEmail", "A valid email address is required.");

        Email = normalized;
        ConfirmEmail();
        return Result.Success();
    }
}
