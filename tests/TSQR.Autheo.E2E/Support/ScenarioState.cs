using System.Text.Json;

namespace TSQR.Autheo.E2E.Support;

public sealed class ScenarioState
{
    public HttpClient Api { get; set; } = null!;

    public HttpResponseMessage? Response { get; set; }

    public string? Body { get; set; }

    public JsonDocument? Json { get; set; }

    public string? AccessToken { get; set; }

    public string? Email { get; set; }

    public string? Password { get; set; }

    public string? FullName { get; set; }

    public string? RefreshToken { get; set; }

    public string? PreviousRefreshToken { get; set; }

    public string? ResetToken { get; set; }

    public List<int> Statuses { get; } = [];

    public List<string> ParallelBodies { get; } = [];
}
