using FoodCycle.UI;

namespace FoodCycle.AppHost;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        FoodCycleApplication.Configure();

        AppServices services;
        try
        {
            services = AppComposition.Create(StartupOptions.Parse(args));
        }
        catch (Exception exception) when (StartupErrors.MessageFor(exception) is { } message)
        {
            // Kullanıcıya Türkçe ileti gösterilir; teknik ayrıntı teşhis kaydına yazılır.
            FoodCycleApplication.ShowStartupError("Veri tabanı açılamadı.\n\n" + message, exception);
            return 1;
        }

        FoodCycleApplication.Run(services);
        return 0;
    }
}
