using System.Security.Cryptography;
using System.Text;
using FoodCycle.Business.Security;

namespace FoodCycle.Tests.Business.Security;

/// <summary>
/// Saklanan özetin biçim ve sınır doğrulaması (DD-43). Reddedilen girdiler PBKDF2 hesabına ulaşmadan
/// <see cref="PasswordVerificationResult.MalformedHash"/> döner; testler yalnızca üretim API'si üzerinden çalışır.
/// </summary>
public class PasswordHashFormatTests
{
    private const string Parola = "Demo-Parola-2026!";

    private static readonly PasswordHasher Hasher = new();
    private static readonly string Tuz16 = Convert.ToBase64String(Enumerable.Repeat((byte)7, 16).ToArray());
    private static readonly string Ozet32 = Convert.ToBase64String(Enumerable.Repeat((byte)9, 32).ToArray());

    private static string Uret(
        string kimlik = "FCPBKDF2",
        string surum = "1",
        string algoritma = "SHA256",
        string iterasyon = "600000",
        string? tuz = null,
        string? ozet = null) =>
        string.Join('$', kimlik, surum, algoritma, iterasyon, tuz ?? Tuz16, ozet ?? Ozet32);

    private static string B64(int bayt) => Convert.ToBase64String(Enumerable.Repeat((byte)5, bayt).ToArray());

    /// <summary>Geçerli biçimde, parolanın gerçek PBKDF2 özetini verilen iterasyonla üretir (test kodu kendi hesabını yapar).</summary>
    private static string GercekOzet(string parola, int iterasyon)
    {
        var tuz = RandomNumberGenerator.GetBytes(16);
        var ozet = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(parola), tuz, iterasyon, HashAlgorithmName.SHA256, 32);
        return Uret(iterasyon: iterasyon.ToString(System.Globalization.CultureInfo.InvariantCulture), tuz: Convert.ToBase64String(tuz), ozet: Convert.ToBase64String(ozet));
    }

    public static TheoryData<string, string> BozukOzetler()
    {
        var veri = new TheoryData<string, string>
        {
            // Bileşen sayısı
            { "5 bilesen", string.Join('$', "FCPBKDF2", "1", "SHA256", "600000", Tuz16) },
            { "7 bilesen", Uret() + "$x" },
            { "sondaki ayirac", Uret() + "$" },
            { "yalniz ayiraclar", "$$$$$" },
            { "tek parca", "FCPBKDF2" },
            // Kimlik
            { "kimlik kucuk harf", Uret(kimlik: "fcpbkdf2") },
            { "kimlik eksik", Uret(kimlik: "FCPBKDF") },
            { "kimlik bos", Uret(kimlik: "") },
            // Sürüm
            { "surum 0", Uret(surum: "0") },
            { "surum 2", Uret(surum: "2") },
            { "surum 01", Uret(surum: "01") },
            { "surum bos", Uret(surum: "") },
            { "surum bosluklu", Uret(surum: "1 ") },
            // Algoritma
            { "SHA512", Uret(algoritma: "SHA512") },
            { "SHA1", Uret(algoritma: "SHA1") },
            { "sha256 kucuk", Uret(algoritma: "sha256") },
            { "algoritma bos", Uret(algoritma: "") },
            // İterasyon
            { "iter 599999", Uret(iterasyon: "599999") },
            { "iter 10000 (eski)", Uret(iterasyon: "10000") },
            { "iter 0", Uret(iterasyon: "0") },
            { "iter negatif", Uret(iterasyon: "-1") },
            { "iter 2000001", Uret(iterasyon: "2000001") },
            { "iter taskin", Uret(iterasyon: "99999999999") },
            { "iter ondalik", Uret(iterasyon: "600000.0") },
            { "iter ustel", Uret(iterasyon: "6e5") },
            { "iter arti isaretli", Uret(iterasyon: "+600000") },
            { "iter bas sifirli", Uret(iterasyon: "0600000") },
            { "iter bosluklu", Uret(iterasyon: " 600000") },
            { "iter sonda bosluk", Uret(iterasyon: "600000 ") },
            { "iter tam genislik rakam", Uret(iterasyon: "６００００００") },
            { "iter harf", Uret(iterasyon: "abc") },
            { "iter bos", Uret(iterasyon: "") },
            // Tuz
            { "tuz 15 bayt", Uret(tuz: B64(15)) },
            { "tuz 17 bayt", Uret(tuz: B64(17)) },
            { "tuz 32 bayt", Uret(tuz: B64(32)) },
            { "tuz bos", Uret(tuz: "") },
            { "tuz gecersiz base64", Uret(tuz: "!!!!!!!!!!!!!!!!!!!!!!!!") },
            { "tuz url guvenli", Uret(tuz: "AAAAAAAAAAAAAAAAAAAA-_==") },
            { "tuz bosluk iceren", Uret(tuz: "AAAAAAAAAAAA AAAAAAAAAA==") },
            { "tuz dolgusuz", Uret(tuz: Tuz16.TrimEnd('=')) },
            { "tuz kanonik degil", Uret(tuz: "AAAAAAAAAAAAAAAAAAAAAB==") },
            // Özet
            { "ozet 31 bayt", Uret(ozet: B64(31)) },
            { "ozet 33 bayt", Uret(ozet: B64(33)) },
            { "ozet 64 bayt", Uret(ozet: B64(64)) },
            { "ozet bos", Uret(ozet: "") },
            { "ozet gecersiz base64", Uret(ozet: new string('*', 44)) },
            { "ozet dolgusuz", Uret(ozet: Ozet32.TrimEnd('=')) },
            // Uzunluk
            { "257+ karakter", Uret() + new string('A', 200) },
            { "10000 karakter", new string('A', 10_000) },
            { "yalniz bosluk", "                " }
        };

        return veri;
    }

    [Theory]
    [MemberData(nameof(BozukOzetler))]
    public void Verify_BozukOzet_MalformedHash(string aciklama, string ozet)
    {
        Assert.NotEmpty(aciklama);
        Assert.Equal(PasswordVerificationResult.MalformedHash, Hasher.Verify(Parola, ozet));
    }

    [Fact]
    public void Verify_SinirdaGecerliSekildeOlanOrnekKabulEdilir_UzunlukSiniriAsilmaz()
    {
        // Üretilen özet 256 karakter sınırının çok altındadır.
        Assert.True(Uret().Length < 256);
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify(Parola, Uret())); // geçerli biçim, eşleşmeyen özet
    }

    // ---------- Kabul aralığı: 600.000 ve üst sınır ----------

    [Fact]
    public void Verify_Iterasyon600000_GercekOzet_Success()
    {
        Assert.Equal(PasswordVerificationResult.Success, Hasher.Verify(Parola, GercekOzet(Parola, 600_000)));
    }

    [Fact]
    public void Verify_Iterasyon2000000_UstSinirKabulEdilir_Success()
    {
        Assert.Equal(PasswordVerificationResult.Success, Hasher.Verify(Parola, GercekOzet(Parola, 2_000_000)));
    }

    [Fact]
    public void Verify_Iterasyon2000000_YanlisParola_Failed()
    {
        Assert.Equal(PasswordVerificationResult.Failed, Hasher.Verify("Yanlis-Parola-1", Uret(iterasyon: "2000000")));
    }

    // ---------- Eski (600.000 altı) özetler başarılı giriş sağlamaz ----------

    [Theory]
    [InlineData(1_000)]
    [InlineData(10_000)]
    [InlineData(100_000)]
    public void Verify_600000AltindakiEskiOzet_DogruParolayla_BileMalformedHash_VeSuccessDegil(int iterasyon)
    {
        // Gerçek ve doğru bir PBKDF2 özeti; yalnızca iterasyonu politikanın altındadır.
        var eski = GercekOzet(Parola, iterasyon);

        var sonuc = Hasher.Verify(Parola, eski);

        Assert.NotEqual(PasswordVerificationResult.Success, sonuc);
        Assert.Equal(PasswordVerificationResult.MalformedHash, sonuc);
    }

    [Fact]
    public void Verify_599999_SinirinAltinda_Reddedilir()
    {
        Assert.Equal(PasswordVerificationResult.MalformedHash, Hasher.Verify(Parola, Uret(iterasyon: "599999")));
    }

    // ---------- Sızıntı ----------

    [Fact]
    public void Verify_BozukOzet_IstisnaFirlatmaz_VeDegerleriBirakmaz()
    {
        var bozuk = Uret(tuz: "!!!") + "-GizliKisim";

        var sonuc = Record.Exception(() => Hasher.Verify(Parola, bozuk));

        Assert.Null(sonuc);
    }
}
