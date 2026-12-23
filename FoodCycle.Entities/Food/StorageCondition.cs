namespace FoodCycle.Entities.Food;

/// <summary>
/// Bağışçının ve talep eden kurumun beyan ettiği saklama koşulu (DD-07, DD-21). Gerçek bir sıcaklık
/// ölçümü veya sıcaklık aralığı değildir; yazılım saklama koşulunu doğrulayamaz ve gıda güvenliğini
/// garanti etmez. Kalem ile talep arasındaki uyum birebir eşitlikle belirlenir.
/// </summary>
public enum StorageCondition
{
    /// <summary>Oda sıcaklığı.</summary>
    Ambient,

    /// <summary>Soğutulmuş.</summary>
    Chilled,

    /// <summary>Dondurulmuş.</summary>
    Frozen
}
