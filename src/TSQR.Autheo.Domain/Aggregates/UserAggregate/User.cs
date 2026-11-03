using System.Net.Mail;

namespace TSQR.Autheo.Domain;

public sealed class User : Entity<UserId>, IAggregateRoot
{
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public RoleName Role { get; private set; }
    public Guid? MemberId { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsEmailConfirmed { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? LastLoginAt { get; private set; }

    private User() { }

    public static User Create(
        UserId id,
        string email,
        string passwordHash,
        string fullName,
        RoleName role,
        Guid? memberId = null,
        bool isActive = true,
        bool isEmailConfirmed = true,
        DateTime? createdAt = null)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email must be provided.", nameof(email));
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Password hash must be provided.", nameof(passwordHash));
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name must be provided.", nameof(fullName));

        var now = DateTime.UtcNow;
        return new User
        {
            Id = id,
            Email = email,
            PasswordHash = passwordHash,
            FullName = fullName,
            Role = role,
            MemberId = memberId,
            IsActive = isActive,
            IsEmailConfirmed = isEmailConfirmed,
            CreatedAt = createdAt ?? now,
            UpdatedAt = now,
            LastLoginAt = null,
        };
    }

    public void RecordLogin(DateTime at) => LastLoginAt = at;
    public void ChangePassword(string newHash)
    {
        if (string.IsNullOrWhiteSpace(newHash))
            throw new ArgumentException("Password hash must be provided.", nameof(newHash));
        PasswordHash = newHash;
        UpdatedAt = DateTime.UtcNow;
    }
    public void Deactivate() { IsActive = false; UpdatedAt = DateTime.UtcNow; }
    public void Activate() { IsActive = true; UpdatedAt = DateTime.UtcNow; }
    public void ConfirmEmail() { IsEmailConfirmed = true; UpdatedAt = DateTime.UtcNow; }

    /// <summary>
    /// Changes the login email after the new address has been verified by the
    /// identity service. Making this method the only write path keeps email
    /// normalized and marks it confirmed.
    /// </summary>
    public void ChangeEmail(string newEmail)
    {
        if (string.IsNullOrWhiteSpace(newEmail))
            throw new ArgumentException("Email must be provided.", nameof(newEmail));

        var normalized = newEmail.Trim().ToLowerInvariant();
        if (normalized.Length > 200 || !MailAddress.TryCreate(normalized, out _))
            throw new ArgumentException("A valid email address is required.", nameof(newEmail));

        Email = normalized;
        ConfirmEmail();
    }
}