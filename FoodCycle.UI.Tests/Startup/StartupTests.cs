using System.Text;
using FoodCycle.AppHost;
using FoodCycle.Business.Setup;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.UI.Tests.Support;

namespace FoodCycle.UI.Tests.Startup;

/// <summary>Başlatma seçenekleri ve bileşim noktası (DD-47): veri tabanı türleri, demo hesapları ve ilk kurulum durumu.</summary>
[Trait("Katman", "UI")]
public sealed class StartupTests
{
    private static string DefaultPath(SqliteDatabaseKind kind) => kind == SqliteDatabaseKind.Demo ? @"C:\varsayilan\demo.db" : @"C:\varsayilan\uretim.db";

    [Fact]
    public void Parse_SecenekYoksa_UretimVeriTabaniVarsayilanYoldadir()
    {
        var options = StartupOptions.Parse([], DefaultPath);

        Assert.Equal(new StartupOptions(SqliteDatabaseKind.Production, @"C:\varsayilan\uretim.db"), options);
    }

    [Fact]
    public void Parse_DemoVeDosyaYolu()
    {
        Assert.Equal(SqliteDatabaseKind.Demo, StartupOptions.Parse(["--demo"], DefaultPath).Kind);
        Assert.Equal(@"C:\varsayilan\demo.db", StartupOptions.Parse(["--demo"], DefaultPath).DatabasePath);
        Assert.Equal(
            new StartupOptions(SqliteDatabaseKind.Demo, @"D:\sunum\fc.db"),
            StartupOptions.Parse(["--database", @"D:\sunum\fc.db", "--demo"], DefaultPath));
        Assert.False(StartupOptions.Parse(["--demo"], DefaultPath).WriteDemoPasswordFile);
        Assert.True(StartupOptions.Parse(["--demo-parola-dosyasi", "--demo"], DefaultPath).WriteDemoPasswordFile);
    }

    [Theory]
    [InlineData("--demo-parola-dosyasi")]
    [InlineData("--demo-parola-dosyasi", "--database", @"D:\uretim.db")]
    public void Parse_ParolaDosyasiDemoOlmadan_Reddedilir(params string[] args)
    {
        var exception = Assert.Throws<ArgumentException>(() => StartupOptions.Parse(args, DefaultPath));

        Assert.Contains("yalnızca --demo ile", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--bilinmeyen")]
    [InlineData("--database")]
    [InlineData("--database", "goreli\\fc.db")]
    [InlineData("--database", " ")]
    public void Parse_GecersizSecenek_KullanimMetniyleReddedilir(params string[] args)
    {
        var exception = Assert.Throws<ArgumentException>(() => StartupOptions.Parse(args, DefaultPath));

        Assert.Contains(StartupOptions.Usage, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Demo_HesapParolalariYalnizcaIlkAcilistaVerilir_VeDosyadaAcikMetinYoktur()
    {
        using var app = UiTestApp.Demo();

        Assert.Equal(5, app.Services.NewDemoCredentials.Count);
        Assert.True(app.Services.IsDemoDatabase);
        Assert.Equal(InitialSetupStatus.Ready, app.Services.InitialSetup.GetStatus().Value);
        var reopened = app.Reopen();
        Assert.Empty(reopened.NewDemoCredentials);

        app.Services.ForgetDemoCredentials();
        Assert.Empty(app.Services.NewDemoCredentials);

        var bytes = File.ReadAllBytes(app.Options.DatabasePath);
        foreach (var email in new[] { UiTestApp.Firin, UiTestApp.Yonetici })
        {
            var password = app.PasswordOf(email);
            Assert.Equal(-1, IndexOf(bytes, Encoding.UTF8.GetBytes(password)));
            Assert.Equal(-1, IndexOf(bytes, Encoding.Unicode.GetBytes(password)));
        }
    }

    [Fact]
    public void Demo_SecenekVerilmezse_ParolaDosyasiYazilmaz()
    {
        using var app = UiTestApp.Demo();

        Assert.Equal(5, app.Services.NewDemoCredentials.Count);
        Assert.Null(app.Services.DemoCredentialsFile);
        Assert.False(File.Exists(DemoCredentialsFile.PathFor(app.Options.DatabasePath)));
    }

    [Fact]
    public void Demo_ParolaDosyasiYalnizcaGecerliKullaniciyaAcikOlusturulur()
    {
        using var app = UiTestApp.Demo(passwordFile: true);

        var security = new FileInfo(app.Services.DemoCredentialsFile!).GetAccessControl();
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().User;
        Assert.True(security.AreAccessRulesProtected);
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(System.Security.Principal.SecurityIdentifier))
            .Cast<System.Security.AccessControl.FileSystemAccessRule>().ToList();
        var rule = Assert.Single(rules);
        Assert.Equal(user, rule.IdentityReference);
        Assert.Equal(System.Security.AccessControl.AccessControlType.Allow, rule.AccessControlType);
    }

    [Fact]
    public void Demo_YeniHesaplarinParolalariDemoDosyasininYaninaYazilir_YenidenAcilistaDegismez()
    {
        using var app = UiTestApp.Demo(passwordFile: true);
        var expected = DemoCredentialsFile.PathFor(app.Options.DatabasePath);

        Assert.Equal(expected, app.Services.DemoCredentialsFile);
        Assert.Equal(Path.GetDirectoryName(Path.GetFullPath(app.Options.DatabasePath)), Path.GetDirectoryName(expected));
        var lines = File.ReadAllLines(expected, Encoding.UTF8);
        Assert.Contains(lines, line => line == "Veri tabanı: " + Path.GetFullPath(app.Options.DatabasePath));
        foreach (var credential in app.Services.NewDemoCredentials)
        {
            var line = Assert.Single(lines, l => l.StartsWith(credential.Email + " ", StringComparison.Ordinal));
            Assert.EndsWith(" " + credential.Password, line, StringComparison.Ordinal);
            Assert.True(app.Services.Authentication.Login(credential.Email, line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1]).IsSuccess);
        }

        var before = File.ReadAllBytes(expected);
        var reopened = app.Reopen();
        Assert.Null(reopened.DemoCredentialsFile);
        Assert.Equal(before, File.ReadAllBytes(expected));
    }

    [Fact]
    public void Uretim_ParolaDosyasiSecenegiVerilseBileYazilmaz()
    {
        using var app = UiTestApp.Production(passwordFile: true);

        Assert.Null(app.Services.DemoCredentialsFile);
        Assert.False(File.Exists(DemoCredentialsFile.PathFor(app.Options.DatabasePath)));
    }

    [Fact]
    public void Uretim_DemoHesabiOlusturmaz_IlkKurulumBekler()
    {
        using var app = UiTestApp.Production();

        Assert.False(app.Services.IsDemoDatabase);
        Assert.Empty(app.Services.NewDemoCredentials);
        Assert.Equal(InitialSetupStatus.SetupRequired, app.Services.InitialSetup.GetStatus().Value);
        Assert.False(app.Services.Authentication.Login(UiTestApp.Yonetici, "herhangi-bir-parola").IsSuccess);
    }

    [Fact]
    public void BozukVeriTabaniDosyasi_TurkceIletiyleReddedilir_VeDosyaDegismez()
    {
        var folder = Path.Combine(Path.GetTempPath(), "FoodCycle.UI.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "bozuk.db");
            var content = Encoding.ASCII.GetBytes(new string('x', 4096));
            File.WriteAllBytes(path, content);

            var exception = Record.Exception(() => AppComposition.Create(new StartupOptions(SqliteDatabaseKind.Production, path)));

            Assert.NotNull(exception);
            Assert.Equal(StartupErrors.UnreadableDatabase, StartupErrors.MessageFor(exception));
            Assert.DoesNotContain("SQLite", StartupErrors.MessageFor(exception), StringComparison.Ordinal);
            Assert.Equal(content, File.ReadAllBytes(path));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // Dosya kilidi geç bırakılırsa geçici klasör işletim sistemine kalır.
            }
        }
    }

    [Fact]
    public void BaslangicHatasi_BilinmeyenIstisnaGenelYakalayiciyaBirakilir_BilinenIletiAynenGosterilir()
    {
        Assert.Null(StartupErrors.MessageFor(new NullReferenceException()));
        Assert.Equal("Kullanım iletisi", StartupErrors.MessageFor(new ArgumentException("Kullanım iletisi")));
        Assert.Equal("Meşgul", StartupErrors.MessageFor(new FoodCycle.DataAccess.Abstractions.StoreBusyException("Meşgul")));
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var start = 0; start <= haystack.Length - needle.Length; start++)
        {
            if (haystack.AsSpan(start, needle.Length).SequenceEqual(needle))
            {
                return start;
            }
        }

        return -1;
    }
}
