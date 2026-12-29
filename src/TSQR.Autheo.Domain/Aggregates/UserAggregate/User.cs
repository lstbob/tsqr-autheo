using System.Net.Mail;
using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Domain;

public sealed class User : Entity<UserId>, IAggregateRoot
{
    private const int MaxFullNameLength = 300;
    private const string UnusablePasswordHash = "!";
    private static readonly TimeSpan RegistrationLifetime = TimeSpan.FromHours(24);

    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public RoleName Role { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsEmailConfirmed { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? LastLoginAt { get; private set; }
    public int EmailVersion { get; private set; }
    public int NameVersion { get; private set; }

    public DateTime RegistrationExpiresAt => CreatedAt.Add(RegistrationLifetime);

    private User(UserId id) : base(id) { }

    /// <summary>
    /// Creates an unconfirmed Regular user without a usable password. The user
    /// sets the first password with the link in the registration email.
    /// </summary>
    public static Result<User> Register(UserId id, string email, string fullName, DateTime? createdAt = null) =>
        Create(
            id,
            (email ?? "").Trim().ToLowerInvariant(),
            UnusablePasswordHash,
            (fullName ?? "").Trim(),
            RoleName.Regular,
            isEmailConfirmed: false,
            createdAt: createdAt);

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
        if (fullName.Length > MaxFullNameLength)
            return new ValidationError("FullName", $"Full name must be at most {MaxFullNameLength} characters.");
        if (!Enum.IsDefined(role))
            return new ValidationError("Role", "Unknown role.");

        var now = DateTime.UtcNow;
        return new User(id)
        {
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
        long rowVersion = 0,
        int emailVersion = 0,
        int nameVersion = 0)
    {
        var user = new User(id)
        {
            Email = email,
            PasswordHash = passwordHash,
            FullName = fullName,
            Role = role,
            IsActive = isActive,
            IsEmailConfirmed = isEmailConfirmed,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            LastLoginAt = lastLoginAt,
            EmailVersion = emailVersion,
            NameVersion = nameVersion,
        };
        user.SetRowVersion(rowVersion);
        return user;
    }

    public bool IsRegistrationExpired(DateTime now) => !IsEmailConfirmed && RegistrationExpiresAt <= now;

    public void RecordLogin(DateTime at) => LastLoginAt = at;

    public Result ChangePassword(string newHash)
    {
        if (string.IsNullOrWhiteSpace(newHash))
            return new ValidationError("PasswordHash", "Password hash must be provided.");

        PasswordHash = newHash;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    /// <summary>
    /// Sets the password from a link that was sent to the email address. The
    /// use of the link also confirms the address.
    /// </summary>
    public Result SetPasswordFromEmailLink(string newHash)
    {
        var changed = ChangePassword(newHash);
        if (changed.IsFailure)
            return changed;

        ConfirmEmail();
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

    public static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    /// <summary>
    /// Applies the email that identity owns. The email confirmation stays as
    /// it is: only the password link confirms an account in this service.
    /// </summary>
    public Result<bool> ApplyEmailFromIdentity(string newEmail, int emailVersion)
    {
        if (emailVersion <= EmailVersion)
            return false;

        var normalized = NormalizeEmail(newEmail);
        if (normalized.Length == 0)
            return new ValidationError("NewEmail", "Email must be provided.");
        if (normalized.Length > 200 || !MailAddress.TryCreate(normalized, out _))
            return new ValidationError("NewEmail", "A valid email address is required.");

        Email = normalized;
        EmailVersion = emailVersion;
        UpdatedAt = DateTime.UtcNow;
        return true;
    }

    public Result<bool> ApplyNameFromIdentity(string fullName, int nameVersion)
    {
        if (nameVersion <= NameVersion)
            return false;

        var trimmed = (fullName ?? "").Trim();
        if (trimmed.Length == 0)
            return new ValidationError("FullName", "Full name must be provided.");
        if (trimmed.Length > MaxFullNameLength)
            return new ValidationError("FullName", $"Full name must be at most {MaxFullNameLength} characters.");

        FullName = trimmed;
        NameVersion = nameVersion;
        UpdatedAt = DateTime.UtcNow;
        return true;
    }
}
