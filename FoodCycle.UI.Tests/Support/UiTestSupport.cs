using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using DevExpress.XtraEditors;
using FoodCycle.AppHost;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Demo;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Users;
using FoodCycle.UI;
using FoodCycle.UI.Common;
using FoodCycle.UI.Rows;

namespace FoodCycle.UI.Tests.Support;

/// <summary>
/// Arayüz testleri için gerçek bileşim: geçici klasörde gerçek SQLite dosyası, <see cref="AppComposition"/> ile kurulan gerçek Business servisleri
/// ve ayarlanabilir saat. Demo veri tabanında rastgele üretilen demo parolaları yalnızca bu test için bellekte tutulur.
/// </summary>
internal sealed class UiTestApp : IDisposable
{
    public const string Firin = "firin@foodcycle.example";
    public const string Asevi = "asevi@foodcycle.example";
    public const string Ogrenci = "ogrenci@foodcycle.example";
    public const string Gonullu = "gonullu@foodcycle.example";
    public const string Yonetici = "admin@foodcycle.example";

    private readonly Dictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);

    private UiTestApp(SqliteDatabaseKind kind, bool demoPasswordFile = false)
    {
        Folder = Path.Combine(Path.GetTempPath(), "FoodCycle.UI.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        Options = new StartupOptions(kind, Path.Combine(Folder, kind == SqliteDatabaseKind.Demo ? "demo.db" : "uretim.db"), demoPasswordFile);
        Time = new MutableTimeProvider(DateTimeOffset.UtcNow);
        Services = AppComposition.Create(Options, Time);
        foreach (var credential in Services.NewDemoCredentials)
        {
            _passwords[credential.Email] = credential.Password;
        }
    }

    public string Folder { get; }

    public StartupOptions Options { get; }

    public MutableTimeProvider Time { get; }

    public AppServices Services { get; }

    public static UiTestApp Demo(bool passwordFile = false) => new(SqliteDatabaseKind.Demo, passwordFile);

    /// <param name="passwordFile">Parola dosyası seçeneği; üretim veri tabanında yok sayılması sınanır (seçenek ayrıştırması bunu zaten reddeder).</param>
    public static UiTestApp Production(bool passwordFile = false) => new(SqliteDatabaseKind.Production, passwordFile);

    public string PasswordOf(string email) => _passwords[email];

    public void RememberPassword(string email, string password) => _passwords[email] = password;

    public AuthenticatedUser Login(string email)
    {
        var result = Services.Authentication.Login(email, PasswordOf(email));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    public UiContext Context(string email, RecordingDialogs? dialogs = null) =>
        new(Services, Login(email), dialogs ?? new RecordingDialogs());

    /// <summary>Aynı dosyayı yeni bir bileşimle yeniden açar (uygulamanın kapatılıp açılması).</summary>
    public AppServices Reopen() => AppComposition.Create(Options, Time);

    /// <summary>Demo veri tabanına testte kullanılacak ek bir gönüllü ekler (DataAccess test yolu; arayüzde kullanıcı oluşturma yoktur).</summary>
    public string AddVolunteer(int id, string email)
    {
        var password = "Gonullu-Parola-" + id;
        var store = SqliteDataStore.Open(new SqliteDatabaseOptions(Options.DatabasePath, Options.Kind));
        Assert.Equal(1, store.SeedUsersIfMissing([new Volunteer(id, "İkinci Gönüllü", email, new PasswordHasher().Hash(password))]));
        _passwords[email] = password;
        return password;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
            // Bağlantılar havuzlanmaz; nadiren dosya kilidi geç bırakılırsa geçici klasör işletim sistemine kalır.
        }
    }
}

/// <summary>Testte ileri alınabilen saat (Business'ın tek zaman kaynağı).</summary>
internal sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan amount) => _now += amount;
}

/// <summary>İletişim kutularını kullanıcı beklemeden yanıtlar ve gösterilenleri kaydeder.</summary>
internal sealed class RecordingDialogs : IUiDialogs
{
    public List<BusinessError> Errors { get; } = [];

    public List<Exception> Unexpected { get; } = [];

    public List<(string Title, string Message)> Infos { get; } = [];

    public List<(string Title, string Message)> Confirmations { get; } = [];

    public bool ConfirmAnswer { get; set; } = true;

    public string? TextAnswer { get; set; }

    public CloseFailedDeliveryInput? CloseFailedAnswer { get; set; }

    public bool NewDonationAnswer { get; set; }

    public bool NewNeedAnswer { get; set; }

    public bool NewUserAnswer { get; set; }

    public List<(string Title, IReadOnlyList<AuditRow> Rows)> Histories { get; } = [];

    public void ShowError(IWin32Window? owner, BusinessError error) => Errors.Add(error);

    public void ShowUnexpected(IWin32Window? owner, Exception exception) => Unexpected.Add(exception);

    public void ShowInfo(IWin32Window? owner, string title, string message) => Infos.Add((title, message));

    public List<(string Title, string Message)> Warnings { get; } = [];

    public void ShowWarning(IWin32Window? owner, string title, string message) => Warnings.Add((title, message));

    /// <summary>Kaydetme penceresinin yanıtı; <c>null</c> vazgeçmedir.</summary>
    public string? PdfPathAnswer { get; set; }

    /// <summary>Kaydetme penceresi her açıldığında önerilen dosya adı.</summary>
    public List<string> SuggestedPdfNames { get; } = [];

    public string? AskPdfPath(IWin32Window? owner, string title, string suggestedFileName)
    {
        SuggestedPdfNames.Add(suggestedFileName);
        return PdfPathAnswer;
    }

    public bool Confirm(IWin32Window? owner, string title, string message)
    {
        Confirmations.Add((title, message));
        return ConfirmAnswer;
    }

    public string? AskText(IWin32Window? owner, string title, string prompt, int maxLength) => TextAnswer;

    public CloseFailedDeliveryInput? AskCloseFailedDelivery(IWin32Window? owner, bool awaitingConfirmation) => CloseFailedAnswer;

    /// <summary>Doluysa yeni bağış penceresi yerine çalışır (ör. kaydı servisle oluşturup <c>true</c> döner).</summary>
    public Func<bool>? NewDonationAction { get; set; }

    public bool ShowNewDonation(IWin32Window? owner, UiContext context) => NewDonationAction?.Invoke() ?? NewDonationAnswer;

    public Func<bool>? NewNeedAction { get; set; }

    public bool ShowNewNeedRequest(IWin32Window? owner, UiContext context) => NewNeedAction?.Invoke() ?? NewNeedAnswer;

    public bool ShowNewUser(IWin32Window? owner, UiContext context) => NewUserAnswer;

    public void ShowHistory(IWin32Window? owner, string title, IReadOnlyList<AuditRow> rows) => Histories.Add((title, rows));
}

/// <summary>
/// WinForms ve DevExpress denetimlerini tek iş parçacıklı (STA) bir ortamda, mesaj döngüsü pompalanarak çalıştırır. Arayüz işlemleri arka plana
/// gider ve sonucu arayüz iş parçacığına döner; test bu dönüşü bekler.
/// </summary>
internal static class Sta
{
    /// <summary>
    /// Bir testin en uzun süresi. <see cref="Pump"/> içindeki 110 saniyelik sınır yalnızca mesaj döngüsü dönerken denetlenir; kalıcı (modal) bir
    /// pencere açılırsa döngü geri dönmez. Bu gözetleyici o durumda testi süresiz bekletmek yerine açık pencerelerin başlıklarıyla başarısız kılar.
    /// </summary>
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(120);

    private static readonly object AppearanceLock = new();
    private static bool _appearanceApplied;

    public static void Run(Func<Task> test)
    {
        Exception? failure = null;
        uint nativeThreadId = 0;
        var thread = new Thread(() =>
        {
            nativeThreadId = GetCurrentThreadId();

            // Mesaj işlenirken (ör. odak kaybında) oluşan yakalanmamış istisna testi başarısız kılar. Olay bağlanmazsa WinForms standart
            // "Microsoft .NET" hata penceresini açar; hata teste yansımaz ve pencere kapatılana kadar test bekler.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, threadScope: true);
            Application.ThreadException += (_, e) => failure ??= e.Exception;

            // Denetime başka iş parçacığından erişim hemen hata verir (WinForms bunu yalnızca hata ayıklayıcı bağlıyken varsayılan yapar).
            // Denetlenmezse sonuç, pencere kapanırken DevExpress içinde rastlantısal bir NullReferenceException olur.
            Control.CheckForIllegalCrossThreadCalls = true;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            lock (AppearanceLock)
            {
                if (!_appearanceApplied)
                {
                    FoodCycleApplication.ApplyAppearance();
                    _appearanceApplied = true;
                }
            }

            try
            {
                var task = test();
                Pump(task);
                task.GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                failure ??= exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(Watchdog))
        {
            throw new TimeoutException(
                $"Arayüz testi {Watchdog.TotalSeconds:0} saniyede bitmedi; arayüz iş parçacığı yanıt vermiyor. Açık pencereler: {OpenWindows(nativeThreadId)}");
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>Arayüz iş parçacığının üst düzey pencereleri (görünür olmayanlar dahil): sınıf adı ve başlık. Tanı içindir.</summary>
    private static string OpenWindows(uint threadId)
    {
        var windows = new List<string>();
        EnumThreadWindows(threadId, (handle, _) =>
        {
            var title = new StringBuilder(256);
            var className = new StringBuilder(256);
            _ = GetWindowText(handle, title, title.Capacity);
            _ = GetClassName(handle, className, className.Capacity);
            windows.Add($"[{className}] \"{title}\"{(IsWindowVisible(handle) ? " (görünür)" : "")}");
            return true;
        }, IntPtr.Zero);
        return windows.Count == 0 ? "yok" : string.Join("; ", windows);
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr handle, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    private static void Pump(Task task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(110);
        while (!task.IsCompleted)
        {
            Application.DoEvents();
            Thread.Sleep(1);
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Arayüz işlemi 110 saniyede tamamlanmadı.");
            }
        }
    }

    /// <summary>Denetimi ekran dışında görünmez bir pencerede barındırır (tablo ve düzen hesapları için tutamaç gerekir).</summary>
    public static XtraForm Host(Control control)
    {
        var host = new XtraForm
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-3000, -3000),
            Size = new Size(1280, 800)
        };
        control.Dock = DockStyle.Fill;
        host.Controls.Add(control);
        host.Show();
        return host;
    }

    /// <summary>Formu ekran dışında gösterir.</summary>
    public static T ShowOffscreen<T>(T form)
        where T : Form
    {
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-3000, -3000);
        form.Show();
        return form;
    }
}
