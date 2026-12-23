using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using FoodCycle.Business.Security;
using Xunit.Abstractions;

namespace FoodCycle.Tests.Business.Security;

/// <summary>
/// BR-17, DD-17, R-05/DD-43: PBKDF2-HMAC-SHA256, 600.000 iterasyon, 16 bayt tuz, 32 bayt özet. Gerçek PBKDF2 hesabı
/// yapan testler bilinçli olarak az tutulur; önbellekli bir özet paylaşılır. Üretim parametreleri zayıflatılmaz.
/// </summary>
public class PasswordHasherTests(ITestOutputHelper output)
{
    private const string Parola = "Demo-Parola-2026!";

    private static readonly PasswordHasher Hasher = new();
    private static readonly Lazy<string> Onbellekli = new(() => Hasher.Hash(Parola));

    // ---------- Biçim ve sabit üretim parametreleri ----------

    [Fact]
    public void Hash_SurumluBicimUretir_VeUretimParametreleriSabittir()
    {
        var parcalar = Onbellekli.Value.Split('$');

        Assert.Equal(6, parcalar.Length);
        Assert.Equal("FCPBKDF2", parcalar[0]);
        Assert.Equal("1", parcalar[1]);
        Assert.Equal("SHA256", parcalar[2]);
        Assert.Equal("600000", parcalar[3]);
        Assert.Equal(16, Convert.FromBase64String(parcalar[4]).Length);
        Assert.Equal(32, Convert.FromBase64String(parcalar[5]).Length);
        Assert.True(Onbellekli.Value.Length <= 256);
    }

    [Fact]
    public void Hash_DuzMetinParolayiIcermez()
    {
        Assert.DoesNotContain(Parola, Onbellekli.Value);
    }

    [Fact]
    public void Hash_AyniParolaIcinFarkliRastgeleTuzlarlaFarkliOzetUretir()
    {
        var ikinci = Hasher.Hash(Parola);

        Assert.NotEqual(Onbellekli.Value, ikinci);
        Assert.NotEqual(Onbellekli.Value.Split('$')[4], ikinci.Split('$')[4]);
        Assert.Equal(PasswordVerificationResult.Success, Hasher.Verify(Parola, ikinci));
    }

    [Fact]
    public void Uretim_IterasyonVerenYapiciVeAyarYoktur()
    {
        var yapicilar = typeof(PasswordHasher).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var acikYontemler = typeof(PasswordHasher).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(m => m.Name).OrderBy(n => n).ToArray();

        var yapici = Assert.Single(yapicilar);
        Assert.Empty(yapici.GetParameters());
        Assert.Empty(typeof(PasswordHasher).GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance));
        Assert.Equal(["Hash", "Verify"], acikYontemler);
        Assert.True(typeof(PasswordHasher).IsSealed);
    }

    [Fact]
    public void SonuctipiSozlesmesi_UcDegerdenOlusur_SuccessRehashNeededYoktur()
    {
        Assert.Equal(["Failed", "MalformedHash", "Success"], Enum.GetNames<PasswordVerificationResult>().OrderBy(n => n).ToArray());
    }

    // ---------- Doğrulama ----------

    [Fact]
    public void Verify_DogruParola_Success()
    {
        Assert.Equal(PasswordVerificationResult.Success, Hasher.Verify(Parola, Onbellekli.Value));
    }

    [Theory]
    [InlineData("Demo-Parola-2026")]
    [InlineData("demo-parola-2026!")]
    [InlineData("Demo-Parola-2026! ")]
    public void Verify_YanlisParola_BuyukKucukHarfVeBoslukDahil_Failed(string yanlis)
    {
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify(yanlis, Onbellekli.Value));
    }

    [Fact]
    public void Verify_UnicodeParola_DogruSuccess_NormalizasyonYapilmaz()
    {
        const string bilesik = "Şifre-ğüşiçö-İıÖ-é"; // U+00E9 bileşik
        var ozet = Hasher.Hash(bilesik);

        Assert.Equal(PasswordVerificationResult.Success, Hasher.Verify(bilesik, ozet));
        // Aynı görünen ama ayrışık (e + U+0301) yazım, normalizasyon olmadığından farklı paroladır.
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify("Şifre-ğüşiçö-İıÖ-é", ozet));
    }

    [Fact]
    public void Verify_OzetiTuzVeIterasyonlaYenidenHesaplayanBagimsizBirTestKoduIleUyumludur()
    {
        var parcalar = Onbellekli.Value.Split('$');
        var beklenen = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(Parola), Convert.FromBase64String(parcalar[4]), 600_000, HashAlgorithmName.SHA256, 32);

        Assert.Equal(Convert.ToBase64String(beklenen), parcalar[5]);
    }

    // ---------- Boş ve geçersiz girdiler ----------

    [Fact]
    public void Hash_NullParola_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => Hasher.Hash(null!));
    }

    [Theory]
    [InlineData("")]
    public void Hash_BosParola_ArgumentException(string bos)
    {
        Assert.Throws<ArgumentException>(() => Hasher.Hash(bos));
    }

    [Fact]
    public void Hash_128KarakterKabul_129KarakterReddedilir()
    {
        Assert.Throws<ArgumentException>(() => Hasher.Hash(new string('a', 129)));
        Assert.StartsWith("FCPBKDF2$1$SHA256$600000$", Hasher.Hash(new string('a', 128)));
    }

    [Fact]
    public void Verify_NullParola_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => Hasher.Verify(null!, Onbellekli.Value));
    }

    [Fact]
    public void Verify_BosVeAsiriUzunParola_GecerliOzettePBKDF2YapmadanFailedDoner()
    {
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify(string.Empty, Onbellekli.Value));
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify(new string('a', 129), Onbellekli.Value));
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify(new string('a', 100_000), Onbellekli.Value));
    }

    [Fact]
    public void Verify_NullVeBosOzet_MalformedHash()
    {
        Assert.Equal(PasswordVerificationResult.MalformedHash, Hasher.Verify(Parola, null!));
        Assert.Equal(PasswordVerificationResult.MalformedHash, Hasher.Verify(Parola, string.Empty));
        Assert.Equal(PasswordVerificationResult.MalformedHash, Hasher.Verify(Parola, "   "));
    }

    [Fact]
    public void Verify_BozukOzetteBilePArolaDogruOlsaBile_Success_Donmez()
    {
        var bozuk = Onbellekli.Value.Replace("FCPBKDF2", "XCPBKDF2", StringComparison.Ordinal);

        Assert.Equal(PasswordVerificationResult.MalformedHash, Hasher.Verify(Parola, bozuk));
    }

    // ---------- Hata metninde sızıntı yok ----------

    [Fact]
    public void IstisnaMesajlari_ParolayiVeOzetiIcermez()
    {
        var uzunParola = new string('s', 129) + "Gizli-Parola-9";

        var hata = Assert.Throws<ArgumentException>(() => Hasher.Hash(uzunParola));

        Assert.DoesNotContain("Gizli-Parola-9", hata.Message);
        Assert.DoesNotContain(uzunParola, hata.ToString());
        Assert.DoesNotContain(Onbellekli.Value, Assert.Throws<ArgumentNullException>(() => Hasher.Verify(null!, Onbellekli.Value)).ToString());
    }

    // ---------- Performans ölçümü (eşik yok; çıktı bilgilendiricidir) ----------

    [Fact]
    [Trait("Kategori", "Ölçüm")]
    public void Olcum_HashVeDogrulamaSuresi_BilgiAmaclidir()
    {
        _ = Hasher.Hash("isinma"); // JIT ve ilk çağrı maliyetini ölçümden ayır

        var hashSureleri = new List<double>();
        var dogrulamaSureleri = new List<double>();
        string ozet = string.Empty;
        for (var i = 0; i < 3; i++)
        {
            var sayac = Stopwatch.StartNew();
            ozet = Hasher.Hash(Parola);
            hashSureleri.Add(sayac.Elapsed.TotalMilliseconds);

            sayac.Restart();
            var sonuc = Hasher.Verify(Parola, ozet);
            dogrulamaSureleri.Add(sayac.Elapsed.TotalMilliseconds);
            Assert.Equal(PasswordVerificationResult.Success, sonuc);
        }

        output.WriteLine($"OLCUM Hash (ms): {string.Join(", ", hashSureleri.Select(s => s.ToString("F1")))}");
        output.WriteLine($"OLCUM Verify (ms): {string.Join(", ", dogrulamaSureleri.Select(s => s.ToString("F1")))}");
    }
}
