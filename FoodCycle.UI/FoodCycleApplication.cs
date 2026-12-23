using System.Globalization;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Localization;
using FoodCycle.Business.Setup;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;

namespace FoodCycle.UI;

/// <summary>
/// Arayüzün giriş noktası. Bileşim noktası (AppHost) önce <see cref="Configure"/>, servisleri kurduktan sonra <see cref="Run"/> çağırır.
/// Akış: demo parolaları (varsa, bir kez) → ilk kurulum durumu → giriş → ana pencere; çıkışta giriş penceresine dönülür.
/// </summary>
public static class FoodCycleApplication
{
    private static readonly IUiDialogs Dialogs = new XtraDialogs();

    /// <summary>Görünüm, Türkçe metinler ve beklenmeyen hata yakalama. Herhangi bir pencere oluşturulmadan önce çağrılır.</summary>
    public static void Configure()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Dialogs.ShowUnexpected(null, e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
            {
                DiagnosticLog.Write(exception);
            }
        };

        ApplyAppearance();
    }

    /// <summary>Görünüm ayarları (testlerde de kullanılır): Türkçe kültür, tema, yazı tipi ve DevExpress metinleri.</summary>
    internal static void ApplyAppearance()
    {
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = turkish;
        CultureInfo.DefaultThreadCurrentUICulture = turkish;
        CultureInfo.CurrentCulture = turkish;
        CultureInfo.CurrentUICulture = turkish;
        WindowsFormsSettings.DefaultFont = new Font("Segoe UI", 9.75f);
        UserLookAndFeel.Default.SetSkinStyle(SkinStyle.WXI);
        Theme.Apply();
        GridLocalizer.Active = new TurkishGridLocalizer();
        Localizer.Active = new TurkishEditorsLocalizer();
    }

    /// <summary>Uygulama açılamadığında (ör. veri tabanı dosyası tanınmıyor) kullanıcıya gösterilecek mesaj.</summary>
    public static void ShowStartupError(string message, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        DiagnosticLog.Write(exception);
        XtraMessageBox.Show(message, "FoodCycle açılamadı", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    public static void Run(AppServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.NewDemoCredentials.Count > 0)
        {
            using var credentials = new DemoCredentialsForm(services.NewDemoCredentials, services.DemoCredentialsFile);
            credentials.ShowDialog();
            services.ForgetDemoCredentials();
        }

        if (!EnsureReady(services))
        {
            return;
        }

        while (true)
        {
            using var login = new LoginForm(services);
            if (login.ShowDialog() != DialogResult.OK || login.AuthenticatedUser is null)
            {
                return;
            }

            using var main = new MainForm(new UiContext(services, login.AuthenticatedUser, Dialogs));
            Application.Run(main);
            if (!main.LogoutRequested)
            {
                return;
            }
        }
    }

    /// <summary>İlk kurulum durumunu denetler; gerekiyorsa kurulum penceresini açar. Devam edilebiliyorsa <c>true</c>.</summary>
    private static bool EnsureReady(AppServices services)
    {
        var status = services.InitialSetup.GetStatus();
        if (!status.IsSuccess)
        {
            Dialogs.ShowError(null, status.Error!);
            return false;
        }

        switch (status.Value)
        {
            case InitialSetupStatus.Ready:
                return true;
            case InitialSetupStatus.SetupRequired:
                using (var setup = new InitialSetupForm(services))
                {
                    if (setup.ShowDialog() != DialogResult.OK)
                    {
                        return false;
                    }
                }

                Dialogs.ShowInfo(null, "İlk kurulum tamamlandı", "Yönetici hesabı oluşturuldu. Şimdi bu hesapla giriş yapabilirsiniz.");
                return true;
            default:
                Dialogs.ShowInfo(
                    null,
                    "Kurtarma gerekli",
                    "Veri tabanında kullanıcı var ancak aktif yönetici hesabı yok. Güvenlik nedeniyle yeni yönetici kendiliğinden oluşturulmaz ve "
                    + "ilk kurulum yeniden açılmaz. Bu durum için tanımlı bir kurtarma yöntemi henüz yoktur; sistem sorumlusuna başvurun.");
                return false;
        }
    }
}
