using Autofac;
using NAPS2.Modules;
using NAPS2.Ocr;
using NAPS2.Scan;
using NAPS2.Sdk.Tests;
using Xunit;

namespace NAPS2.Lib.Tests.Modules;

public class WorkerModuleTests : ContextualTests
{
    [Fact]
    public void HasOcrEngineForAutoRotate()
    {
        using var container = AutoFacHelper.FromModules(new CommonModule(), new ContextModule(ImageContext),
            new WorkerModule());
        Assert.IsType<TesseractOcrEngine>(container.Resolve<ScanningContext>().OcrEngine);
    }

    private class ContextModule(ImageContext imageContext) : Module
    {
        protected override void Load(ContainerBuilder builder)
        {
            builder.RegisterInstance(imageContext).ExternallyOwned();
        }
    }
}
