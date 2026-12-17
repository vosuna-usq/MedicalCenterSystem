using System.Net;
using System.Text;
using System.Text.Json;

namespace MedicalCenter.IntegrationTests;

/// <summary>
/// Stands in for the insurer behind the real typed client and resilience pipeline. Like the simulator, a medical ID
/// ending in "X" is not eligible.
/// </summary>
public sealed class FakeInsurer : HttpMessageHandler
{
    public enum Mode
    {
        /// <summary>Every call fails at once with 503.</summary>
        Down,

        /// <summary>Every call hangs until the pipeline's timeouts cut it off.</summary>
        TimingOut,

        /// <summary>Answers at once: eligible, unless the medical ID ends in "X".</summary>
        Answering,
    }

    private volatile Mode mode = Mode.Down;

    public Mode Current
    {
        get => mode;
        set => mode = value;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        switch (mode)
        {
            case Mode.Down:
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            case Mode.TimingOut:
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("Unreachable.");
            default:
                using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                {
                    var eligible = !body.RootElement.GetProperty("medicalId").GetString()!.EndsWith('X');
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent($$"""{"eligible":{{(eligible ? "true" : "false")}}}""", Encoding.UTF8, "application/json"),
                    };
                }
        }
    }
}
