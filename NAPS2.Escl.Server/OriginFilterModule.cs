using EmbedIO;
using Microsoft.Extensions.Logging;

namespace NAPS2.Escl.Server;

/// <summary>
/// Rejects browser requests (those with an Origin header) from origins that aren't explicitly allowed. CORS headers
/// alone only stop a page from reading the response; without this a "simple" POST could still start a scan.
/// </summary>
internal class OriginFilterModule(IReadOnlyCollection<string> allowedOrigins, ILogger logger) : WebModuleBase("/")
{
    public override bool IsFinalHandler => false;

    protected override Task OnRequestAsync(IHttpContext context)
    {
        var origin = context.Request.Headers[HttpHeaderNames.Origin];
        if (string.IsNullOrWhiteSpace(origin) || allowedOrigins.Contains(EsclServer.NormalizeOrigin(origin)))
        {
            return Task.CompletedTask;
        }
        logger.LogDebug("ESCL server rejected request from origin {Origin}", origin);
        throw HttpException.Forbidden();
    }
}
