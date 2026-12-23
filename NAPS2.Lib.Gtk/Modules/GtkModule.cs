using Autofac;
using NAPS2.EtoForms.Ui;
using NAPS2.ImportExport;
using NAPS2.ImportExport.Email;

namespace NAPS2.Modules;

public class GtkModule : Module
{
    protected override void Load(ContainerBuilder builder)
    {
        builder.RegisterType<LinuxApplicationLifecycle>().As<ApplicationLifecycle>();
        builder.RegisterType<GtkScannedImagePrinter>().As<IScannedImagePrinter>();
        builder.RegisterType<LinuxServiceManager>().As<IOsServiceManager>();
        builder.RegisterType<LinuxOpenWith>().As<IOpenWith>();
        builder.RegisterType<FlatpakSandboxBackend>().As<ISandboxBackend>().SingleInstance();
        builder.RegisterType<ThunderbirdEmailProvider>().As<IEmailProvider>().WithParameter("systemDefault", true);
        builder.RegisterType<StubSystemEmailClients>().As<ISystemEmailClients>();

        builder.RegisterType<GtkDesktopForm>().As<DesktopForm>();

#if TEST_SCENARIOS
        builder.RegisterType<TestScenarios.GtkTestScenarioPlatform>().As<TestScenarios.ITestScenarioPlatform>();
#endif
    }
}
