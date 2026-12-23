using FoodCycle.Business.Auditing;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Demo;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Business.Reporting;
using FoodCycle.Business.Setup;
using FoodCycle.Business.UserManagement;

namespace FoodCycle.UI;

/// <summary>
/// Arayüzün kullandığı Business servisleri (DD-47). Bileşim noktası (AppHost) oluşturur; formlar repository, bağlantı dizgesi veya veri tabanı yolu
/// görmez. Süre aşımı servisi bilinçli olarak yoktur: süre aşımı yalnızca Business servislerinin içinde, güvenilir saatle çalışır.
/// </summary>
public sealed class AppServices
{
    public AppServices(
        AuthenticationService authentication,
        InitialSetupService initialSetup,
        UserManagementService users,
        DonationService donations,
        NeedRequestService needRequests,
        MatchingService matching,
        AllocationService allocations,
        DeliveryService deliveries,
        AllocationQueryService allocationQueries,
        AuditLogService auditLog,
        ReportingService reports,
        bool isDemoDatabase,
        IReadOnlyList<DemoCredential>? newDemoCredentials = null,
        string? databaseFile = null,
        string? demoCredentialsFile = null)
    {
        Authentication = authentication ?? throw new ArgumentNullException(nameof(authentication));
        InitialSetup = initialSetup ?? throw new ArgumentNullException(nameof(initialSetup));
        Users = users ?? throw new ArgumentNullException(nameof(users));
        Donations = donations ?? throw new ArgumentNullException(nameof(donations));
        NeedRequests = needRequests ?? throw new ArgumentNullException(nameof(needRequests));
        Matching = matching ?? throw new ArgumentNullException(nameof(matching));
        Allocations = allocations ?? throw new ArgumentNullException(nameof(allocations));
        Deliveries = deliveries ?? throw new ArgumentNullException(nameof(deliveries));
        AllocationQueries = allocationQueries ?? throw new ArgumentNullException(nameof(allocationQueries));
        AuditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
        Reports = reports ?? throw new ArgumentNullException(nameof(reports));
        IsDemoDatabase = isDemoDatabase;
        NewDemoCredentials = newDemoCredentials ?? [];
        DatabaseFile = databaseFile;
        DemoCredentialsFile = demoCredentialsFile;
    }

    public AuthenticationService Authentication { get; }

    public InitialSetupService InitialSetup { get; }

    public UserManagementService Users { get; }

    public DonationService Donations { get; }

    public NeedRequestService NeedRequests { get; }

    public MatchingService Matching { get; }

    public AllocationService Allocations { get; }

    public DeliveryService Deliveries { get; }

    public AllocationQueryService AllocationQueries { get; }

    public AuditLogService AuditLog { get; }

    public ReportingService Reports { get; }

    /// <summary>Açık olan veri tabanı demo veri tabanı mı (durum çubuğunda gösterilir).</summary>
    public bool IsDemoDatabase { get; }

    /// <summary>
    /// Açık veri tabanı dosyasının tam yolu; yalnızca gösterim içindir (giriş penceresi ve durum çubuğu), kayıtların hangi dosyada olduğunu
    /// anlaşılır kılar. Arayüz bu yolla dosyaya erişmez; bağlantı AppHost'ta kurulur.
    /// </summary>
    public string? DatabaseFile { get; }

    /// <summary>Bu açılışta yeni demo hesaplarının giriş bilgilerinin yazıldığı metin dosyası (DD-53); yazılmadıysa <c>null</c>.</summary>
    public string? DemoCredentialsFile { get; }

    /// <summary>Veri tabanı türü ve dosya yolu, tek satır (giriş penceresi ve durum çubuğu için).</summary>
    public string DatabaseDescription =>
        (IsDemoDatabase ? "Demo veri tabanı" : "Üretim veri tabanı") + (string.IsNullOrEmpty(DatabaseFile) ? string.Empty : ": " + DatabaseFile);

    /// <summary>
    /// Durum çubuğu için kısa açıklama: tür, dosya adı ve bulunduğu klasörün adı. Demo ve üretim ayrımı açık kalır; tam yol istenirse
    /// <see cref="DatabaseDescription"/> ile gösterilir.
    /// </summary>
    public string DatabaseShortDescription
    {
        get
        {
            var kind = IsDemoDatabase ? "Demo veri tabanı" : "Üretim veri tabanı";
            if (string.IsNullOrEmpty(DatabaseFile))
            {
                return kind;
            }

            var folder = Path.GetFileName(Path.GetDirectoryName(DatabaseFile));
            return $"{kind}: {Path.GetFileName(DatabaseFile)}" + (string.IsNullOrEmpty(folder) ? string.Empty : $" ({folder})");
        }
    }

    /// <summary>Bu açılışta yeni oluşturulan demo hesaplarının parolaları; yalnızca bir kez gösterilir ve sonra bellekten bırakılır.</summary>
    public IReadOnlyList<DemoCredential> NewDemoCredentials { get; private set; }

    internal void ForgetDemoCredentials() => NewDemoCredentials = [];
}
