namespace FoodCycle.Entities.Food;

/// <summary>
/// Miktar birimi (BR-01, DD-08). Birimler arasında otomatik dönüşüm yoktur ve farklı birimlerin miktarları
/// toplanmaz. <see cref="Adet"/> ve <see cref="Paket"/> için tam sayı miktar, <see cref="Kg"/> için ondalıklı
/// miktar kuralı bu enum'da değil, kalem doğrulamasında uygulanır.
/// </summary>
public enum Unit
{
    Adet,
    Kg,
    Paket
}
