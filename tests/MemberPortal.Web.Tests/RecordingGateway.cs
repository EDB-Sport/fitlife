using System.Net;
using System.Text;

namespace MemberPortal.Web.Tests;

/// <summary>The gateway in front of a service: answers one status and body, and remembers the requests.</summary>
internal sealed class RecordingGateway(HttpStatusCode status, string body) : HttpMessageHandler
{
    public List<Uri?> Uris { get; } = [];

    public List<HttpMethod> Methods { get; } = [];

    public string? Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uris.Add(request.RequestUri);
        Methods.Add(request.Method);
        if (request.Content is not null)
        {
            Body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
