using DevExpress.XtraEditors;
using FoodCycle.Business.Common;
using FoodCycle.Business.Setup;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Forms;

/// <summary>Giriş, güvenli ilk kurulum, rol menüleri ve çıkış (DD-47; FR-01, FR-03, FR-04).</summary>
[Trait("Katman", "UI")]
public sealed class SessionFormsTests
{
    [Fact]
    public void Giris_YanlisParola_HataGosterir_ParolaAlaniniTemizler_VeOturumAcmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new LoginForm(app.Services));
        form.EmailEdit.Text = Firin;
        form.PasswordEdit.Text = "yanlis-parola";

        await form.SubmitAsync();

        Assert.Null(form.AuthenticatedUser);
        Assert.Equal(string.Empty, form.PasswordEdit.Text);
        Assert.False(string.IsNullOrWhiteSpace(form.ErrorLabel.Text));
        Assert.DoesNotContain("yanlis-parola", form.ErrorLabel.Text, StringComparison.Ordinal);
        Assert.True(form.LoginButton.Enabled);
        Assert.True(form.Visible);
    });

    [Fact]
    public void Giris_DogruBilgiler_KullaniciyiVeIzinleriniDondurur() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new LoginForm(app.Services));
        form.EmailEdit.Text = "  ASEVI@foodcycle.example ";
        form.PasswordEdit.Text = app.PasswordOf(Asevi);

        await form.SubmitAsync();

        Assert.Equal(DialogResult.OK, form.DialogResult);
        Assert.Equal(UserRole.Recipient, form.AuthenticatedUser!.Role);
        Assert.Contains(Permission.AcceptProposal, form.AuthenticatedUser.Permissions);
        Assert.Equal(string.Empty, form.PasswordEdit.Text);
    });

    [Fact]
    public void Pasiflestirilen_Kullanici_GirisYapamaz_VeYoneticiKendiniPasiflestiremez() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs();
        var admin = app.Context(Yonetici, dialogs);
        var users = new UsersModule(admin);
        using (Sta.Host(users))
        {
            await users.RefreshDataAsync();
            var firin = users.Rows.Single(row => row.Email == Firin);

            dialogs.ConfirmAnswer = false;
            await users.DeactivateAsync(firin);
            Assert.True(users.Rows.Single(row => row.Email == Firin).IsActive);

            dialogs.ConfirmAnswer = true;
            await users.DeactivateAsync(firin);
            Assert.False(users.Rows.Single(row => row.Email == Firin).IsActive);
            Assert.Empty(dialogs.Errors);

            var self = users.Rows.Single(row => row.Email == Yonetici);
            await users.DeactivateAsync(self);
            Assert.Equal(BusinessErrorCode.InvalidState, Assert.Single(dialogs.Errors).Code);
            Assert.True(users.Rows.Single(row => row.Email == Yonetici).IsActive);
        }

        using var form = Sta.ShowOffscreen(new LoginForm(app.Services));
        form.EmailEdit.Text = Firin;
        form.PasswordEdit.Text = app.PasswordOf(Firin);
        await form.SubmitAsync();
        Assert.Null(form.AuthenticatedUser);
        Assert.Equal(BusinessErrorCode.InactiveUser, app.Services.Authentication.Login(Firin, app.PasswordOf(Firin)).Error!.Code);
        Assert.Contains(ErrorTexts.Message(app.Services.Authentication.Login(Firin, app.PasswordOf(Firin)).Error!), form.ErrorLabel.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void IlkKurulum_ParolalarEslesmezseKayitYapmaz_SonraTekYoneticiOlusturur() => Sta.Run(async () =>
    {
        using var app = Production();
        const string email = "yonetici@kurum.example";
        const string password = "Ilk-Kurulum-Parolasi-2026";

        using (var form = Sta.ShowOffscreen(new InitialSetupForm(app.Services)))
        {
            Fill(form, "Sistem Yöneticisi", email, password, password + "x");
            await form.SubmitAsync();
            Assert.Equal("Parolalar eşleşmiyor.", form.ErrorLabel.Text);
            Assert.Equal(InitialSetupStatus.SetupRequired, app.Services.InitialSetup.GetStatus().Value);

            Fill(form, "Sistem Yöneticisi", email, password, password);
            await form.SubmitAsync();
            Assert.Equal(DialogResult.OK, form.DialogResult);
            Assert.Equal(string.Empty, form.PasswordEdit.Text);
        }

        Assert.Equal(InitialSetupStatus.Ready, app.Services.InitialSetup.GetStatus().Value);
        app.RememberPassword(email, password);
        var admin = app.Login(email);
        Assert.Equal(UserRole.Admin, admin.Role);

        using (var second = Sta.ShowOffscreen(new InitialSetupForm(app.Services)))
        {
            Fill(second, "İkinci Yönetici", "ikinci@kurum.example", password, password);
            await second.SubmitAsync();
            Assert.NotEqual(DialogResult.OK, second.DialogResult);
            Assert.False(string.IsNullOrWhiteSpace(second.ErrorLabel.Text));
        }

        Assert.Single(app.Services.Users.ListUsers(admin.UserId).Value);
        Assert.Empty(app.Services.AuditLog.ListEvents(admin.UserId).Value);
    });

    [Theory]
    [InlineData(Yonetici, new[] { "Genel bakış", "Kullanıcılar", "Eşleştirme", "Tahsisler ve teslimatlar", "Bağışlar", "İhtiyaç talepleri", "İşlem geçmişi", "Raporlar" })]
    [InlineData(Firin, new[] { "Genel bakış", "Bağışlarım", "Tahsislerim", "Raporlar" })]
    [InlineData(Asevi, new[] { "Genel bakış", "Teklifler ve teslimatlar", "Taleplerim", "Raporlar" })]
    [InlineData(Gonullu, new[] { "Genel bakış", "Açık görevler", "Görevlerim", "Raporlar" })]
    public void AnaPencere_MenuyuRoleGoreKurar_IlkEkraniAcar_VeCikisYapar(string email, string[] expectedMenu) => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new MainForm(app.Context(email)));

        Assert.Equal(expectedMenu, form.MenuItems);
        foreach (var item in expectedMenu)
        {
            await form.ShowModuleAsync(item);
            Assert.NotNull(form.ActiveModule);
        }

        Assert.Contains(DisplayNames.Of(app.Login(email).Role), form.StatusText.Text, StringComparison.Ordinal);
        Assert.Contains("Demo veri tabanı", form.StatusText.Text, StringComparison.Ordinal);

        form.Logout();
        Assert.True(form.LogoutRequested);
    });

    [Fact]
    public void UzunIslem_SuresinceDenetimKapalidir_SonraYenidenAcilir() => Sta.Run(async () =>
    {
        using var host = Sta.Host(new PanelControl());
        var button = Ui.Button("Kaydet");
        host.Controls.Add(button);
        using var release = new ManualResetEventSlim();

        var pending = UiOperation.RunAsync(button, () => release.Wait(TimeSpan.FromSeconds(10)));
        Assert.False(button.Enabled);
        Assert.True(button.UseWaitCursor);

        release.Set();
        Assert.True(await pending);
        Assert.True(button.Enabled);
        Assert.False(button.UseWaitCursor);
    });

    [Fact]
    public void UstUsteBinenIslemler_BittigindeDenetimAcikKalir() => Sta.Run(async () =>
    {
        using var host = Sta.Host(new PanelControl());
        var button = Ui.Button("Yenile");
        host.Controls.Add(button);
        using var first = new ManualResetEventSlim();
        using var second = new ManualResetEventSlim();

        var a = UiOperation.RunAsync(button, () => first.Wait(TimeSpan.FromSeconds(10)));
        var b = UiOperation.RunAsync(button, () => second.Wait(TimeSpan.FromSeconds(10)));
        first.Set();
        await a;
        Assert.False(button.Enabled);

        second.Set();
        await b;
        Assert.True(button.Enabled);
        Assert.False(button.UseWaitCursor);
    });

    [Fact]
    public void AnaPencere_YalnizcaEtkinEkranGorunur_IlkAcilisVeMenuTiklamasiCakisincaEkranAcikKalir() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new MainForm(app.Context(Yonetici)));

        await form.ShowModuleAsync("Kullanıcılar");
        var users = form.ActiveModule!;
        await form.ShowModuleAsync("İşlem geçmişi");
        var audit = form.ActiveModule!;
        for (var i = 0; i < 200 && !users.Enabled; i++)
        {
            await Task.Delay(25);
        }

        Assert.False(users.Visible);
        Assert.True(audit.Visible);
        Assert.True(users.Enabled);
        Assert.True(audit.Enabled);
    });

    private static void Fill(InitialSetupForm form, string name, string email, string password, string repeat)
    {
        form.NameEdit.Text = name;
        form.EmailEdit.Text = email;
        form.PasswordEdit.Text = password;
        form.PasswordRepeatEdit.Text = repeat;
    }
}
