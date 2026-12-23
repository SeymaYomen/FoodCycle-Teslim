using FoodCycle.Business.Auditing;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Demo;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reporting;
using FoodCycle.Business.Reservations;
using FoodCycle.Business.Security;
using FoodCycle.Business.Setup;
using FoodCycle.Business.UserManagement;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.UI;

namespace FoodCycle.AppHost;

/// <summary>
/// Bileşim noktası (DD-47): veri tabanını açar ve şemasını doğrular, Business servislerini tek bir veri deposu, güvenilir saat
/// (<see cref="TimeProvider"/>) ve parola özetleyiciyle kurar. Formlar yalnızca <see cref="AppServices"/> görür; bağlantı dizgesi burada kalır,
/// dosya yolu arayüze yalnızca gösterim için verilir. Demo veri tabanında eksik demo hesapları eklenir; üretim veri tabanına demo verisi yazılmaz.
/// </summary>
internal static class AppComposition
{
    public static AppServices Create(StartupOptions options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var time = timeProvider ?? TimeProvider.System;
        var store = SqliteDataStore.Open(new SqliteDatabaseOptions(options.DatabasePath, options.Kind));
        var hasher = new PasswordHasher();

        IReadOnlyList<DemoCredential> credentials = [];
        string? credentialsFile = null;
        if (options.Kind == SqliteDatabaseKind.Demo)
        {
            credentials = new DemoDataSeeder(store, store, hasher).SeedDemoUsers().NewCredentials;
            if (options.WriteDemoPasswordFile)
            {
                credentialsFile = DemoCredentialsFile.Write(options.DatabasePath, credentials, time.GetLocalNow().DateTime);
            }
        }

        var expiration = new ExpirationService(store);
        return new AppServices(
            new AuthenticationService(store, hasher),
            new InitialSetupService(store, store, hasher),
            new UserManagementService(store, time, hasher),
            new DonationService(store, time),
            new NeedRequestService(store, time),
            new MatchingService(store, time, expiration),
            new AllocationService(store, time, expiration),
            new DeliveryService(store, time, expiration),
            new AllocationQueryService(store, time),
            new AuditLogService(store),
            new ReportingService(store, time),
            isDemoDatabase: options.Kind == SqliteDatabaseKind.Demo,
            newDemoCredentials: credentials,
            databaseFile: Path.GetFullPath(options.DatabasePath),
            demoCredentialsFile: credentialsFile);
    }
}
