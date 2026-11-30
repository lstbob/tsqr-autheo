using Reqnroll;

namespace TSQR.Autheo.E2E.Support;

[Binding]
public sealed class Hooks(ScenarioState state)
{
    [BeforeScenario("api")]
    public void StartScenario() =>
        state.Api = new HttpClient { BaseAddress = new Uri(E2EConfig.BaseUrl + "/") };

    [AfterScenario]
    public void EndScenario()
    {
        state.Json?.Dispose();
        state.Response?.Dispose();
        state.Api?.Dispose();
    }
}
