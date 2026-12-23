using System.Threading;
using NAPS2.Escl;
using NAPS2.Remoting.Server;
using NAPS2.Scan;
using NAPS2.Scan.Internal;
using NAPS2.Sdk.Tests.Mocks;
using NSubstitute;
using Xunit;

namespace NAPS2.Sdk.Tests.Remoting;

public class ScanJobTests : ContextualTests
{
    [Theory]
    [InlineData(null, 75)]
    [InlineData(0, 100)]
    [InlineData(25, 75)]
    [InlineData(99, 1)]
    [InlineData(100, 0)]
    public async Task HigherCompressionFactorMeansLowerQuality(int? compressionFactor, int expectedQuality)
    {
        var bridge = new MockScanBridge();
        var scanBridgeFactory = Substitute.For<IScanBridgeFactory>();
        scanBridgeFactory.Create(Arg.Any<ScanOptions>()).Returns(bridge);
        var job = new ScanJob(
            ScanningContext,
            new ScanController(ScanningContext, scanBridgeFactory),
            new ScanDevice(ScanOptionsValidator.SystemDefaultDriver, "testID", "testName"),
            new EsclScanSettings { CompressionFactor = compressionFactor });

        job.Start();
        await job.WaitForNextDocument(CancellationToken.None);

        Assert.Equal(expectedQuality, bridge.LastOptions.Quality);
    }
}
