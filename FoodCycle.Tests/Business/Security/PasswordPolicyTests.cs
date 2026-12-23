using FoodCycle.Business.Security;

namespace FoodCycle.Tests.Business.Security;

/// <summary>
/// Yeni parola kuralı (DD-49): en az 15 Unicode kod noktası, en çok 128 UTF-16 kod birimi, karmaşıklık yok, kırpma ve normalleştirme yok.
/// </summary>
public class PasswordPolicyTests
{
    private const string Emoji = "\U0001F34E"; // elma; tek kod noktası, iki UTF-16 kod birimi

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void BosParola_Reddedilir(string? parola)
    {
        var hata = PasswordPolicy.Validate(parola);

        Assert.NotNull(hata);
        Assert.Equal("password", hata.Value.Field);
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(16, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void AsciiUzunlukSinirlari(int uzunluk, bool gecerli)
    {
        Assert.Equal(gecerli, PasswordPolicy.Validate(new string('a', uzunluk)) is null);
    }

    [Fact]
    public void KarmasiklikIstenmez_YalnizcaKucukHarfVeBosluklarKabul()
    {
        Assert.Null(PasswordPolicy.Validate("yalnizca harfler"));
        Assert.Null(PasswordPolicy.Validate(new string(' ', 15)));
    }

    [Fact]
    public void BastakiVeSondakiBosluklar_Sayilir_Kirpilmaz()
    {
        const string parola = " onuc harfli12 ";
        Assert.Equal(15, parola.Length);
        Assert.Null(PasswordPolicy.Validate(parola));
        Assert.NotNull(PasswordPolicy.Validate(parola.Trim()));
    }

    [Fact]
    public void AltSinir_KodNoktasiylaOlculur_VekilCiftiTekSayilir()
    {
        var ondort = string.Concat(Enumerable.Repeat(Emoji, 14));
        var onbes = string.Concat(Enumerable.Repeat(Emoji, 15));
        Assert.Equal(28, ondort.Length);

        Assert.Equal(14, PasswordPolicy.CountCodePoints(ondort));
        Assert.NotNull(PasswordPolicy.Validate(ondort));
        Assert.Null(PasswordPolicy.Validate(onbes));
    }

    [Fact]
    public void UstSinir_Utf16KodBirimiyleOlculur()
    {
        var altmisdort = string.Concat(Enumerable.Repeat(Emoji, 64));
        var altmisbes = string.Concat(Enumerable.Repeat(Emoji, 65));
        Assert.Equal(128, altmisdort.Length);

        Assert.Null(PasswordPolicy.Validate(altmisdort));
        Assert.NotNull(PasswordPolicy.Validate(altmisbes));
    }

    [Fact]
    public void TurkceHarfler_TekKodNoktasidir()
    {
        const string parola = "ğüşıöçĞÜŞİÖÇ123";
        Assert.Equal(15, PasswordPolicy.CountCodePoints(parola));
        Assert.Null(PasswordPolicy.Validate(parola));
    }

    [Fact]
    public void BirlesikIsaretler_NormalizeEdilmez()
    {
        // "e" + birleşik akut vurgu: NFC'de tek kod noktası olurdu; kural normalleştirme yapmaz ve iki kod noktası sayar.
        var parola = string.Concat(Enumerable.Repeat("é", 7)) + "a";
        Assert.Equal(15, PasswordPolicy.CountCodePoints(parola));
        Assert.Equal(8, PasswordPolicy.CountCodePoints(parola.Normalize(System.Text.NormalizationForm.FormC)));

        Assert.Null(PasswordPolicy.Validate(parola));
    }

    [Fact]
    public void HataMesaji_ParolayiIcermez_VeAlanAdiniKullanir()
    {
        const string parola = "gizli1234";

        var hata = PasswordPolicy.Validate(parola, "initialPassword");

        Assert.NotNull(hata);
        Assert.Equal("initialPassword", hata.Value.Field);
        Assert.DoesNotContain(parola, hata.Value.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void KuralaUyanHerParola_OzetleyicininSinirindadir()
    {
        Assert.Equal(128, PasswordPolicy.MaxUtf16Length);
        Assert.Equal(15, PasswordPolicy.MinCodePoints);

        // Kurala uyan en uzun parola özetlenebilir; bir kod birimi fazlası hem kural hem özetleyici tarafından reddedilir.
        var hasher = new PasswordHasher();
        Assert.NotEmpty(hasher.Hash(new string('a', PasswordPolicy.MaxUtf16Length)));
        Assert.Throws<ArgumentException>(() => hasher.Hash(new string('a', PasswordPolicy.MaxUtf16Length + 1)));
    }
}
