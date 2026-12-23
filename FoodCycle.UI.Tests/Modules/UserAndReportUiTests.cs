using FoodCycle.Business.Common;
using FoodCycle.Business.Reporting;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Modules;

/// <summary>
/// DD-49 ve F3-9 ekranları gerçek DevExpress denetimleri ve gerçek SQLite ile: yöneticinin hesap oluşturması (üretim veri tabanında ilk
/// kurulumdan sonra) ve rol kapsamlı rapor ekranı. Kurallar Business'tadır; testler ekranın servis sonucunu doğru gösterdiğini sınar.
/// </summary>
[Trait("Katman", "UI")]
public sealed class UserAndReportUiTests
{
    private const string AdminEmail = "yonetici@kurum.example";
    private const string AdminPassword = "ilk kurulum parolası 2026";
    private const string NewPassword = "yeni hesap başlangıç parolası";

    [Fact]
    public void UretimVeriTabani_YoneticiAlicKurumOlusturur_YenidenAcinincaGirisYapilir() => Sta.Run(async () =>
    {
        using var app = Production();
        var admin = SetUpAdmin(app);

        using (var form = Sta.ShowOffscreen(new NewUserForm(app.Context(AdminEmail))))
        {
            Editors.Select(form.RoleEdit, UserRole.Recipient);
            Assert.True(form.OrganizationEdit.Enabled);
            Assert.True(form.LocationXEdit.Enabled);
            form.NameEdit.Text = "Aşevi Sorumlusu";
            form.EmailEdit.Text = "asevi@kurum.example";
            form.PasswordEdit.Text = NewPassword;
            form.PasswordRepeatEdit.Text = NewPassword;
            form.OrganizationEdit.Text = "Umut Aşevi";
            form.AddressEdit.Text = "Merkez Mah. 7";
            form.LocationXEdit.Value = -3.5m;
            form.LocationYEdit.Value = 2m;

            await form.SaveAsync();

            Assert.Equal(DialogResult.OK, form.DialogResult);
            Assert.Equal(string.Empty, form.PasswordEdit.Text);
            Assert.Equal(string.Empty, form.PasswordRepeatEdit.Text);
            Assert.Equal(2, form.CreatedUserId);
        }

        var reopened = app.Reopen();
        var login = reopened.Authentication.Login("ASEVI@kurum.example", NewPassword);
        Assert.True(login.IsSuccess, login.Error?.Message);
        Assert.Equal(UserRole.Recipient, login.Value.Role);
        Assert.Contains(reopened.AuditLog.ListEvents(admin).Value, e => e.Action == "Create" && e.EntityId == 2 && e.ActorId == admin);
    });

    [Fact]
    public void YeniKullanici_ParolalarEslesmez_KisaParola_VeAyniEposta_HesapOlusturmaz() => Sta.Run(async () =>
    {
        using var app = Production();
        var admin = SetUpAdmin(app);

        using var form = Sta.ShowOffscreen(new NewUserForm(app.Context(AdminEmail)));
        Editors.Select(form.RoleEdit, UserRole.Volunteer);
        Assert.False(form.OrganizationEdit.Enabled);
        Assert.False(form.AddressEdit.Enabled);
        form.NameEdit.Text = "Gönüllü";
        form.EmailEdit.Text = "gonullu@kurum.example";

        form.PasswordEdit.Text = NewPassword;
        form.PasswordRepeatEdit.Text = NewPassword + "x";
        await form.SaveAsync();
        Assert.Equal("Parolalar eşleşmiyor.", form.ErrorLabel.Text);

        form.PasswordEdit.Text = "kısa parola";
        form.PasswordRepeatEdit.Text = "kısa parola";
        await form.SaveAsync();
        Assert.Contains("en az 15", form.ErrorLabel.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("kısa parola", form.ErrorLabel.Text, StringComparison.Ordinal);

        form.EmailEdit.Text = AdminEmail.ToUpperInvariant();
        form.PasswordEdit.Text = NewPassword;
        form.PasswordRepeatEdit.Text = NewPassword;
        await form.SaveAsync();
        Assert.Contains("kayıtlı bir hesap", form.ErrorLabel.Text, StringComparison.Ordinal);

        Assert.NotEqual(DialogResult.OK, form.DialogResult);
        Assert.Single(app.Services.Users.ListUsers(admin).Value);
    });

    [Fact]
    public void KullanicilarEkrani_YeniKullaniciKomutu_ListeyiYeniler() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs { NewUserAnswer = false };
        var module = new UsersModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        var before = module.Rows.Count;
        Assert.NotNull(module.FindAction(UsersModule.NewUserText));

        await module.CreateUserAsync();
        Assert.Equal(string.Empty, module.StatusLabel.Text);

        var created = app.Services.Users.CreateUser(app.Login(Yonetici).UserId,
            new Business.UserManagement.NewUserInput(UserRole.Volunteer, "Yeni Gönüllü", "yeni@foodcycle.example", NewPassword));
        Assert.True(created.IsSuccess, created.Error?.Message);
        dialogs.NewUserAnswer = true;
        await module.CreateUserAsync();
        Assert.Equal(before + 1, module.Rows.Count);
        Assert.Contains("oluşturuldu", module.StatusLabel.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void YoneticiOlmayanBaglam_HesapOlusturamaz_HataBusinesstanGelir() => Sta.Run(async () =>
    {
        using var app = Demo();

        using var form = Sta.ShowOffscreen(new NewUserForm(app.Context(Gonullu)));
        Editors.Select(form.RoleEdit, UserRole.Admin);
        form.NameEdit.Text = "Sahte Yönetici";
        form.EmailEdit.Text = "sahte@foodcycle.example";
        form.PasswordEdit.Text = NewPassword;
        form.PasswordRepeatEdit.Text = NewPassword;
        await form.SaveAsync();

        Assert.NotEqual(DialogResult.OK, form.DialogResult);
        Assert.False(string.IsNullOrWhiteSpace(form.ErrorLabel.Text));
        Assert.False(app.Services.Authentication.Login("sahte@foodcycle.example", NewPassword).IsSuccess);
    });

    [Theory]
    [InlineData(Yonetici, ReportScope.All, new[] { "Özet grafikler", "Ürünler", "İhtiyaçlar", "Onaylı teslimatlar", "Tahsis durumları", "Kullanıcılar" })]
    [InlineData(Firin, ReportScope.OwnDonations, new[] { "Özet grafikler", "Ürünler", "Onaylı teslimatlar", "Tahsis durumları" })]
    [InlineData(Asevi, ReportScope.OwnNeedRequests, new[] { "Özet grafikler", "İhtiyaçlar", "Onaylı teslimatlar", "Tahsis durumları" })]
    [InlineData(Gonullu, ReportScope.OwnDeliveries, new[] { "Özet grafikler", "Onaylı teslimatlar", "Tahsis durumları" })]
    public void Raporlar_RoleGoreKapsam_TeslimSonrasiSayilar_VeriTabaniDegismez(string email, ReportScope scope, string[] tabs) => Sta.Run(async () =>
    {
        using var app = Demo();
        CompleteDelivery(app);
        var adminId = app.Login(Yonetici).UserId;
        var eventsBefore = app.Services.AuditLog.ListEvents(adminId).Value.Count;

        var module = new ReportsModule(app.Context(email));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        var report = module.Report!;
        Assert.Equal(scope, report.Scope);
        Assert.Equal(tabs, module.VisibleTabs);

        // Grafikler raporun sayılarını gösterir (adet); birimli miktar grafiğe girmez.
        Assert.Equal([("Onaylı teslimat", 1), ("Onay bekleyen", 0), ("Teslim başarısız", 0)],
            module.OutcomeChart.Bars.Select(bar => (bar.Label, bar.Value)));
        Assert.Equal(
            report.AllocationsByStatus.Where(count => count.Count > 0).Select(count => (DisplayNames.Of(count.Status), count.Count)),
            module.StatusChart.Bars.Select(bar => (bar.Label, bar.Value)));
        Assert.Contains(module.StatusChart.Bars, bar => bar.Label == "Teslim edildi" && bar.Value == 1);
        var delivery = Assert.Single(report.ConfirmedDeliveries);
        Assert.Equal(10m, delivery.Quantity);
        Assert.Equal(email is Yonetici or Gonullu, delivery.VolunteerName is not null);
        Assert.Single((IReadOnlyList<DeliveryReportRow>)module.Deliveries.DataSource);
        Assert.Contains("Onaylı teslimat: 1", module.SummaryLabel.Text, StringComparison.Ordinal);
        if (scope is ReportScope.All or ReportScope.OwnDonations)
        {
            var ekmek = Assert.Single(((IReadOnlyList<ProductReportRow>)module.Products.DataSource), p => p.ProductName == "Ekmek");
            Assert.True(ekmek.Delivered >= 10m);
        }

        if (scope == ReportScope.OwnDeliveries)
        {
            Assert.Contains("Görev sayısı: 1", module.SummaryLabel.Text, StringComparison.Ordinal);
        }

        Assert.Equal(eventsBefore, app.Services.AuditLog.ListEvents(adminId).Value.Count);
    });

    [Fact]
    public void Raporlar_GecersizTarihAraligi_HataGosterir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs();
        var module = new ReportsModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);

        module.FromEdit.EditValue = new DateTime(2026, 12, 20, 12, 0, 0);
        module.ToEdit.EditValue = new DateTime(2026, 12, 10, 12, 0, 0);
        await module.RefreshDataAsync();

        Assert.Null(module.Report);
        Assert.Equal(BusinessErrorCode.Validation, Assert.Single(dialogs.Errors).Code);
        Assert.Contains("Bitiş zamanı", module.StatusLabel.Text, StringComparison.Ordinal);
    });

    private static int SetUpAdmin(UiTestApp app)
    {
        Assert.True(app.Services.InitialSetup.CreateInitialAdmin("Sistem Yöneticisi", AdminEmail, AdminPassword).IsSuccess);
        app.RememberPassword(AdminEmail, AdminPassword);
        return app.Login(AdminEmail).UserId;
    }

    /// <summary>10 ekmeklik öneri oluşturur; alıcı kabul eder, gönüllü üstlenir, teslim alır, bırakır; alıcı onaylar.</summary>
    private static void CompleteDelivery(UiTestApp app)
    {
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        Ok(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId));
        var volunteer = app.Login(Gonullu).UserId;
        Ok(app.Services.Deliveries.ClaimTask(volunteer, allocationId));
        Ok(app.Services.Deliveries.ReportPickedUp(volunteer, allocationId));
        Ok(app.Services.Deliveries.ReportDroppedOff(volunteer, allocationId));
        Ok(app.Services.Deliveries.ConfirmDelivery(app.Login(Asevi).UserId, allocationId));
    }

    private static void Ok(OperationResult result) => Assert.True(result.IsSuccess, result.Error?.Message);

    private static void Ok<T>(OperationResult<T> result)
        where T : notnull => Assert.True(result.IsSuccess, result.Error?.Message);
}
