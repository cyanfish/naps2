using System.Threading;
using NAPS2.Scan;
using NAPS2.Scan.Internal;
using NSubstitute;
using Xunit;

namespace NAPS2.Sdk.Tests.Scan;

public class ScanControllerProgressTests : ContextualTests
{
    [Fact]
    public async Task EstimatesProgressFromPreviousScan()
    {
        var bridgeFactory = Substitute.For<IScanBridgeFactory>();
        bridgeFactory.Create(Arg.Any<ScanOptions>()).Returns(new SlowPageBridge(CreateScannedImage));
        var controller = new ScanController(ScanningContext, bridgeFactory);
        var progress = new List<double>();
        controller.PageProgress += (_, args) => progress.Add(args.Progress);
        var options = new ScanOptions { Device = new ScanDevice(Driver.Escl, Guid.NewGuid().ToString(), "name") };

        await controller.Scan(options).ToListAsync();
        Assert.Empty(progress);

        await controller.Scan(options).ToListAsync();
        Assert.NotEmpty(progress);
        Assert.All(progress, x => Assert.InRange(x, 0.01, 1));
    }

    private class SlowPageBridge(Func<ProcessedImage> createImage) : IScanBridge
    {
        public Task GetDevices(ScanOptions options, CancellationToken cancelToken, Action<ScanDevice> callback) =>
            throw new NotSupportedException();

        public Task<ScanCaps> GetCaps(ScanOptions options, CancellationToken cancelToken) =>
            throw new NotSupportedException();

        public async Task Scan(ScanOptions options, CancellationToken cancelToken, IScanEvents scanEvents,
            Action<ProcessedImage, PostProcessingContext> callback)
        {
            scanEvents.PageStart();
            await Task.Delay(700);
            callback(createImage(), new PostProcessingContext());
        }
    }
}
