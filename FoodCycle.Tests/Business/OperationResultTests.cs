using FoodCycle.Business.Common;
using FoodCycle.Entities.Validation;

namespace FoodCycle.Tests.Business;

public class OperationResultTests
{
    // --- OperationResult ---

    [Fact]
    public void Success_BasariliDirVeHataYoktur()
    {
        var sonuc = OperationResult.Success();

        Assert.True(sonuc.IsSuccess);
        Assert.Null(sonuc.Error);
    }

    [Fact]
    public void Failure_KodVeMesajiTasir()
    {
        var sonuc = OperationResult.Failure(BusinessErrorCode.PermissionDenied, "Bu işlem için yetkiniz yok.");

        Assert.False(sonuc.IsSuccess);
        Assert.NotNull(sonuc.Error);
        Assert.Equal(BusinessErrorCode.PermissionDenied, sonuc.Error.Code);
        Assert.Equal("Bu işlem için yetkiniz yok.", sonuc.Error.Message);
        Assert.Empty(sonuc.Error.FieldErrors);
    }

    [Fact]
    public void Failure_AlanHatalariniKorurVeKopyalar()
    {
        var alanHatalari = new List<ValidationError> { new("RequiredBy", "Gerekli tarih geçmiş olamaz.") };

        var sonuc = OperationResult.Failure(BusinessErrorCode.Validation, "Talep geçersiz.", alanHatalari);
        alanHatalari.Add(new ValidationError("Unit", "Sonradan eklenen hata."));

        Assert.Equal([new ValidationError("RequiredBy", "Gerekli tarih geçmiş olamaz.")], sonuc.Error!.FieldErrors);
    }

    [Fact]
    public void Failure_NullHataReddedilir()
    {
        Assert.Throws<ArgumentNullException>(() => OperationResult.Failure(null!));
        Assert.Throws<ArgumentNullException>(() => OperationResult<string>.Failure(null!));
    }

    // --- OperationResult<T> ---

    [Fact]
    public void GenelSuccess_DegeriTasir()
    {
        var sonuc = OperationResult<string>.Success("tamam");

        Assert.True(sonuc.IsSuccess);
        Assert.Null(sonuc.Error);
        Assert.Equal("tamam", sonuc.Value);
    }

    [Fact]
    public void GenelSuccess_NullDegerReddedilir()
    {
        Assert.Throws<ArgumentNullException>(() => OperationResult<string>.Success(null!));
    }

    [Fact]
    public void GenelFailure_HatayiTasirVeDegerOkunamaz()
    {
        var sonuc = OperationResult<string>.Failure(BusinessErrorCode.NotFound, "Kayıt bulunamadı.");

        Assert.False(sonuc.IsSuccess);
        Assert.Equal(BusinessErrorCode.NotFound, sonuc.Error!.Code);
        Assert.Equal("Kayıt bulunamadı.", sonuc.Error.Message);
        Assert.Throws<InvalidOperationException>(() => sonuc.Value);
    }

    // --- BusinessError ---

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void BusinessError_BosMesajReddedilir(string? mesaj)
    {
        Assert.ThrowsAny<ArgumentException>(() => new BusinessError(BusinessErrorCode.Validation, mesaj!));
        Assert.ThrowsAny<ArgumentException>(() => OperationResult.Failure(BusinessErrorCode.Validation, mesaj!));
    }

    [Fact]
    public void BusinessError_TanimsizKodReddedilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BusinessError((BusinessErrorCode)999, "Mesaj."));
    }

    [Fact]
    public void BusinessErrorCode_KontrolluKumeyiKorur()
    {
        Assert.Equal(
            [
                "Validation", "InvalidCredentials", "InactiveUser", "PermissionDenied", "NotOwner",
                "NotFound", "InvalidState", "Expired", "Conflict", "StoreBusy"
            ],
            Enum.GetNames<BusinessErrorCode>());
    }
}
