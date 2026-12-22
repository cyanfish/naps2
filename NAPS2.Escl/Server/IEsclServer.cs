using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging;

namespace NAPS2.Escl.Server;

public interface IEsclServer : IDisposable
{
    void AddDevice(EsclDeviceConfig deviceConfig);
    void RemoveDevice(EsclDeviceConfig deviceConfig);
    Task Start();
    Task Stop();
    public EsclSecurityPolicy SecurityPolicy { get; set; }
    public X509Certificate2? Certificate { get; set; }

    /// <summary>
    /// Browser origins (e.g. "https://app.example.com") allowed to call the server. When non-empty, CORS headers are
    /// only sent to these origins, requests from other origins are rejected with 403, and
    /// EsclSecurityPolicy.ServerAllowAnyOrigin is ignored. Requests without an Origin header are not affected.
    /// </summary>
    public string[] AllowedOrigins { get; set; }
    ILogger Logger { get; set; }
}