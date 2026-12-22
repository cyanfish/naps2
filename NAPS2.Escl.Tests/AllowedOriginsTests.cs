using System.Net;
// ReSharper disable once RedundantUsingDirective
using System.Net.Http;
using NAPS2.Escl.Server;
using NSubstitute;
using Xunit;

namespace NAPS2.Escl.Tests;

public class AllowedOriginsTests
{
    private const string ALLOWED_ORIGIN = "https://app.example.com";

    private static async Task<(EsclServer server, string url)> StartServer(
        EsclSecurityPolicy securityPolicy, params string[] allowedOrigins)
    {
        var server = new EsclServer
        {
            SecurityPolicy = securityPolicy | EsclSecurityPolicy.ServerDisableHttps,
            AllowedOrigins = allowedOrigins
        };
        var deviceConfig = new EsclDeviceConfig
        {
            Capabilities = new EsclCapabilities
            {
                Version = "2.0",
                MakeAndModel = "HP Blah",
                Uuid = Guid.NewGuid().ToString("D")
            },
            CreateJob = _ => Substitute.For<IEsclScanJob>()
        };
        server.AddDevice(deviceConfig);
        await server.Start();
        return (server, $"http://[{IPAddress.IPv6Loopback}]:{deviceConfig.Port}/eSCL/ScannerCapabilities");
    }

    private static async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? origin)
    {
        using var httpClient = new HttpClient();
        var request = new HttpRequestMessage(method, url);
        if (origin != null)
        {
            request.Headers.Add("Origin", origin);
        }
        if (method == HttpMethod.Options)
        {
            request.Headers.Add("Access-Control-Request-Method", "POST");
        }
        return await httpClient.SendAsync(request);
    }

    private static string? AllowOriginHeader(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) ? values.Single() : null;

    [Fact(Timeout = 60_000)]
    public async Task AllowedOriginGetsCorsHeader()
    {
        var (server, url) = await StartServer(EsclSecurityPolicy.None, ALLOWED_ORIGIN);
        using var _ = server;

        var response = await Send(HttpMethod.Get, url, ALLOWED_ORIGIN);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ALLOWED_ORIGIN, AllowOriginHeader(response));
    }

    [Fact(Timeout = 60_000)]
    public async Task OtherOriginIsRejected()
    {
        var (server, url) = await StartServer(EsclSecurityPolicy.ServerAllowAnyOrigin, ALLOWED_ORIGIN);
        using var _ = server;

        var response = await Send(HttpMethod.Get, url, "https://evil.example.com");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(AllowOriginHeader(response));
    }

    [Fact(Timeout = 60_000)]
    public async Task RequestWithoutOriginIsNotAffected()
    {
        var (server, url) = await StartServer(EsclSecurityPolicy.None, ALLOWED_ORIGIN);
        using var _ = server;

        var response = await Send(HttpMethod.Get, url, null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(AllowOriginHeader(response));
    }

    [Fact(Timeout = 60_000)]
    public async Task PreflightFromAllowedOrigin()
    {
        var (server, url) = await StartServer(EsclSecurityPolicy.None, "HTTPS://APP.EXAMPLE.COM/");
        using var _ = server;

        var response = await Send(HttpMethod.Options, url, ALLOWED_ORIGIN);

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(ALLOWED_ORIGIN, AllowOriginHeader(response));
    }

    [Fact(Timeout = 60_000)]
    public async Task AllowAnyOriginWithoutList()
    {
        var (server, url) = await StartServer(EsclSecurityPolicy.ServerAllowAnyOrigin);
        using var _ = server;

        var response = await Send(HttpMethod.Get, url, "https://any.example.com");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("*", AllowOriginHeader(response));
    }
}
