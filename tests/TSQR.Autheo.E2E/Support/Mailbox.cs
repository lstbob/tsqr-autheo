using System.Text.Json;
using System.Text.RegularExpressions;

namespace TSQR.Autheo.E2E.Support;

public static class Mailbox
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };

    private const string LinkPattern = @"https?://\S+/reset-password\?token=(\S+)";

    public static async Task<string> WaitForPasswordToken(string recipient, string subject)
    {
        var link = Regex.Match(await WaitForText(recipient, subject), LinkPattern);
        Assert.True(link.Success, "The email has no password link.");
        Assert.DoesNotContain("/portal", link.Value);
        return Uri.UnescapeDataString(link.Groups[1].Value);
    }

    public static async Task<string> WaitForText(string recipient, string subject)
    {
        var query = $"to:\"{recipient}\" subject:\"{subject}\"";
        var search = $"{E2EConfig.MailUrl}/api/v1/search?query={Uri.EscapeDataString(query)}";
        for (var attempt = 0; attempt < 30; attempt++)
        {
            using var found = JsonDocument.Parse(await Client.GetStringAsync(search));
            var messages = found.RootElement.GetProperty("messages");
            if (messages.GetArrayLength() > 0)
            {
                var id = messages[0].GetProperty("ID").GetString();
                using var message = JsonDocument.Parse(
                    await Client.GetStringAsync($"{E2EConfig.MailUrl}/api/v1/message/{id}"));
                return message.RootElement.GetProperty("Text").GetString()!;
            }

            await Task.Delay(500);
        }

        throw new TimeoutException("The email did not arrive.");
    }
}
