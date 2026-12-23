using System.Runtime.InteropServices;
using FoodCycle.Entities.Users;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Forms;

/// <summary>
/// Demo parolasının panoya yalnızca parola olarak kopyalanması ve giriş penceresindeki "Parolayı göster" seçeneği (FR-01, P-17). Testler gerçek
/// panoya dokunmaz: pano yazıcısı kayıt tutan bir işlevle değiştirilir.
/// </summary>
[Trait("Katman", "UI")]
public sealed class LoginHelpUiTests
{
    [Fact]
    public void DemoHesaplari_ParolayiKopyala_YalnizcaSeciliParolayiYazar_VeKopyalananParolaIleGirisYapilir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var copied = new List<string>();
        string? email;
        using (var credentials = Sta.ShowOffscreen(new DemoCredentialsForm(app.Services.NewDemoCredentials, copied.Add)))
        {
            Assert.Equal(5, credentials.Rows.Count);
            credentials.SelectRow(Asevi);

            email = credentials.CopySelectedPassword();

            Assert.Equal(Asevi, email);
            Assert.Equal([app.PasswordOf(Asevi)], copied);
            Assert.Contains(Asevi, credentials.CopyStatus.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(app.PasswordOf(Asevi), credentials.CopyStatus.Text, StringComparison.Ordinal);
        }

        using var login = Sta.ShowOffscreen(new LoginForm(app.Services));
        login.EmailEdit.Text = email;
        login.PasswordEdit.Text = copied.Single();
        await login.SubmitAsync();

        Assert.Equal(DialogResult.OK, login.DialogResult);
        Assert.Equal(UserRole.Recipient, login.AuthenticatedUser!.Role);
    });

    [Fact]
    public void DemoHesaplari_CtrlC_SatiriDegilYalnizcaParolayiKopyalar_DigerTuslarIslenmez() => Sta.Run(() =>
    {
        using var app = Demo();
        var copied = new List<string>();
        using var form = Sta.ShowOffscreen(new DemoCredentialsForm(app.Services.NewDemoCredentials, copied.Add));
        form.SelectRow(Yonetici);

        Assert.True(form.TryHandleCopyKey(Keys.Control | Keys.C));
        Assert.True(form.TryHandleCopyKey(Keys.Control | Keys.Insert));
        Assert.False(form.TryHandleCopyKey(Keys.C));
        Assert.False(form.TryHandleCopyKey(Keys.Control | Keys.V));

        Assert.Equal([app.PasswordOf(Yonetici), app.PasswordOf(Yonetici)], copied);
        Assert.DoesNotContain(copied, text => text.Contains('\t') || text.Contains('@') || text.Contains("Parola", StringComparison.Ordinal));
        return Task.CompletedTask;
    });

    [Fact]
    public void DemoHesaplari_PanoKullanilamazsa_AnlasilirIletiVerir_ParolayiGostermez() => Sta.Run(() =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new DemoCredentialsForm(
            app.Services.NewDemoCredentials, _ => throw new ExternalException("pano meşgul")));
        form.SelectRow(Firin);

        Assert.Null(form.CopySelectedPassword());

        Assert.Contains("Pano şu anda kullanılamıyor", form.CopyStatus.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(app.PasswordOf(Firin), form.CopyStatus.Text, StringComparison.Ordinal);
        return Task.CompletedTask;
    });

    [Fact]
    public void DemoHesaplari_ParolaDosyasiVarsaYoluGosterilir_YoksaYalnizcaSimdiUyarisiKalir() => Sta.Run(() =>
    {
        using var app = Demo(passwordFile: true);
        using (var withFile = Sta.ShowOffscreen(new DemoCredentialsForm(app.Services.NewDemoCredentials, _ => { }, app.Services.DemoCredentialsFile)))
        {
            Assert.Contains(app.Services.DemoCredentialsFile!, withFile.NoteText, StringComparison.Ordinal);
            Assert.DoesNotContain("YALNIZCA ŞİMDİ", withFile.NoteText, StringComparison.Ordinal);
        }

        using var withoutFile = Sta.ShowOffscreen(new DemoCredentialsForm(app.Services.NewDemoCredentials, _ => { }));
        Assert.Contains("YALNIZCA ŞİMDİ", withoutFile.NoteText, StringComparison.Ordinal);
        return Task.CompletedTask;
    });

    [Fact]
    public void Giris_ParolayiGoster_KapaliBaslar_GosterimiDegistirir_VeGirisiBozmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new LoginForm(app.Services));
        Assert.False(form.ShowPasswordCheck.Checked);
        Assert.True(form.PasswordEdit.Properties.UseSystemPasswordChar);

        form.ShowPasswordCheck.Checked = true;
        Assert.False(form.PasswordEdit.Properties.UseSystemPasswordChar);
        form.ShowPasswordCheck.Checked = false;
        Assert.True(form.PasswordEdit.Properties.UseSystemPasswordChar);

        form.ShowPasswordCheck.Checked = true;
        form.EmailEdit.Text = Gonullu;
        form.PasswordEdit.Text = app.PasswordOf(Gonullu);
        await form.SubmitAsync();

        Assert.Equal(DialogResult.OK, form.DialogResult);
        Assert.Equal(UserRole.Volunteer, form.AuthenticatedUser!.Role);
        Assert.Equal(string.Empty, form.PasswordEdit.Text);
    });
}
