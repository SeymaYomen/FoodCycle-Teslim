using FoodCycle.Entities.Validation;

namespace FoodCycle.Tests.Entities;

public class ValidationResultTests
{
    [Fact]
    public void Success_GecerliDirVeHataIcermez()
    {
        Assert.True(ValidationResult.Success.IsValid);
        Assert.Empty(ValidationResult.Success.Errors);
    }

    [Fact]
    public void HataIcerenSonuc_GecersizdirVeHatalariSirayiylaTasir()
    {
        var sonuc = new ValidationResult(
        [
            new ValidationError("ProductName", "Ürün adı girilmelidir."),
            new ValidationError("Unit", "Birim seçilmelidir.")
        ]);

        Assert.False(sonuc.IsValid);
        Assert.Equal(["ProductName", "Unit"], sonuc.Errors.Select(h => h.Field));
        Assert.Equal("Birim seçilmelidir.", sonuc.Errors[1].Message);
    }

    [Fact]
    public void HataYoksa_BosKoleksiyonlaOlusturulanSonucGecerlidir()
    {
        Assert.True(new ValidationResult([]).IsValid);
    }

    [Fact]
    public void Hatalar_DisaridanDegistirilemez()
    {
        var sonuc = new ValidationResult([new ValidationError("Unit", "Birim seçilmelidir.")]);

        var koleksiyon = Assert.IsAssignableFrom<ICollection<ValidationError>>(sonuc.Errors);

        Assert.True(koleksiyon.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => koleksiyon.Add(new ValidationError("X", "Y")));
        Assert.Throws<NotSupportedException>(() => koleksiyon.Clear());
        Assert.IsNotType<ValidationError[]>(sonuc.Errors); // dizi olarak geri dönüştürülüp değiştirilemez
    }

    [Fact]
    public void Kaynak_KoleksiyonSonradanDegisirse_SonucEtkilenmez()
    {
        var kaynak = new List<ValidationError> { new("Unit", "Birim seçilmelidir.") };
        var sonuc = new ValidationResult(kaynak);

        kaynak.Add(new ValidationError("ProductName", "Ürün adı girilmelidir."));
        kaynak.Clear();

        Assert.Single(sonuc.Errors);
        Assert.Equal("Unit", sonuc.Errors[0].Field);
    }

    [Fact]
    public void NullHataKoleksiyonu_Reddedilir()
    {
        Assert.Throws<ArgumentNullException>(() => new ValidationResult(null!));
    }

    [Fact]
    public void ValidationError_DegereGoreEsitlenir()
    {
        Assert.Equal(new ValidationError("Unit", "Birim seçilmelidir."), new ValidationError("Unit", "Birim seçilmelidir."));
        Assert.NotEqual(new ValidationError("Unit", "Birim seçilmelidir."), new ValidationError("ProductName", "Birim seçilmelidir."));
    }
}
