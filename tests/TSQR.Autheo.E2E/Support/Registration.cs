using System.Net.Http.Json;

namespace TSQR.Autheo.E2E.Support;

public static class Registration
{
    public const string LinkSubject = "Finish your TownsSquare registration";

    public static async Task Complete(HttpClient api, string email, string password, string fullName)
    {
        using var registered = await api.PostAsJsonAsync("api/auth/register", new { email, fullName });
        Assert.Equal(200, (int)registered.StatusCode);

        var token = await Mailbox.WaitForPasswordToken(email, LinkSubject);
        using var set = await api.PostAsJsonAsync("api/auth/reset-password", new { token, newPassword = password });
        Assert.Equal(200, (int)set.StatusCode);
    }
}
