namespace TSQR.Autheo.Infrastructure.Options;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string FromAddress { get; set; } = "no-reply@townssquare.local";
    public string FromName { get; set; } = "TownsSquare";
    public string PasswordResetUrl { get; set; } = "http://localhost:3000/reset-password";

    /// <summary>
    /// Local-development fallback. When enabled, the logging sender writes the
    /// raw reset token to the application log. Never enable this in production.
    /// </summary>
    public bool LogResetToken { get; set; }

    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public string? SmtpUserName { get; set; }
    public string? SmtpPassword { get; set; }
}
