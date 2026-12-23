using FoodCycle.Business.Accounting;
using FoodCycle.Business.Auditing;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;

namespace FoodCycle.UI.Common;

/// <summary>Enum değerlerinin arayüzdeki Türkçe adları. Yalnızca gösterim içindir; iş kuralı içermez.</summary>
internal static class DisplayNames
{
    public static string Of(FoodCategory value) => value switch
    {
        FoodCategory.BakeryGoods => "Unlu mamul",
        FoodCategory.FruitVegetable => "Meyve-sebze",
        FoodCategory.PackagedGoods => "Paketli ürün",
        FoodCategory.DairyProducts => "Süt ürünü",
        FoodCategory.PreparedMeals => "Hazırlanmış yemek",
        _ => value.ToString()
    };

    public static string Of(Unit value) => value switch
    {
        Unit.Adet => "Adet",
        Unit.Kg => "Kg",
        Unit.Paket => "Paket",
        _ => value.ToString()
    };

    public static string Of(StorageCondition value) => value switch
    {
        StorageCondition.Ambient => "Oda sıcaklığı",
        StorageCondition.Chilled => "Soğuk zincir",
        StorageCondition.Frozen => "Dondurulmuş",
        _ => value.ToString()
    };

    public static string Of(Priority value) => value switch
    {
        Priority.High => "Yüksek",
        Priority.Medium => "Orta",
        Priority.Low => "Düşük",
        _ => value.ToString()
    };

    public static string Of(NeedRequestStatus value) => value switch
    {
        NeedRequestStatus.Open => "Açık",
        NeedRequestStatus.Closed => "Kapandı",
        _ => value.ToString()
    };

    public static string Of(AllocationStatus value) => value switch
    {
        AllocationStatus.Proposed => "Önerildi",
        AllocationStatus.Accepted => "Kabul edildi",
        AllocationStatus.Assigned => "Gönüllü atandı",
        AllocationStatus.PickedUp => "Teslim alındı",
        AllocationStatus.AwaitingConfirmation => "Onay bekliyor",
        AllocationStatus.Delivered => "Teslim edildi",
        AllocationStatus.Rejected => "Reddedildi",
        AllocationStatus.Cancelled => "İptal edildi",
        AllocationStatus.Expired => "Süresi doldu",
        AllocationStatus.DeliveryFailed => "Teslim başarısız",
        _ => value.ToString()
    };

    public static string Of(UserRole value) => value switch
    {
        UserRole.Donor => "Bağışçı",
        UserRole.Recipient => "Alıcı kurum",
        UserRole.Volunteer => "Gönüllü",
        UserRole.Admin => "Yönetici",
        _ => value.ToString()
    };

    public static string Of(DonationDisplayStatus value) => value switch
    {
        DonationDisplayStatus.Open => "Açık",
        DonationDisplayStatus.InProgress => "Dağıtımda",
        DonationDisplayStatus.PartiallyDelivered => "Kısmen teslim edildi",
        DonationDisplayStatus.Completed => "Tamamlandı",
        DonationDisplayStatus.Closed => "Kapandı",
        _ => value.ToString()
    };

    /// <summary>Denetim kaydındaki sabit eylem adının Türkçe karşılığı; kayıtta saklanan değer değişmez.</summary>
    public static string AuditAction(string value) => value switch
    {
        AuditActions.Create => "Oluşturma",
        AuditActions.Propose => "Öneri",
        AuditActions.Accept => "Kabul",
        AuditActions.Reject => "Ret",
        AuditActions.Assign => "Görev üstlenme",
        AuditActions.PickUp => "Teslim alma",
        AuditActions.DropOff => "Teslim bırakma",
        AuditActions.Confirm => "Teslim onayı",
        AuditActions.Cancel => "İptal",
        AuditActions.Expire => "Süre dolumu",
        AuditActions.CloseFailedDelivery => "Başarısız teslimatı kapatma",
        AuditActions.ReportDeliveryProblem => "Teslimat sorunu kaydı",
        AuditActions.CloseNeedRequest => "Talep kapanışı",
        AuditActions.Activate => "Etkinleştirme",
        AuditActions.Deactivate => "Pasifleştirme",
        _ => value
    };

    /// <summary>Denetim kaydındaki sabit kayıt türü adının Türkçe karşılığı.</summary>
    public static string AuditEntity(string value) => value switch
    {
        AuditEntityTypes.User => "Kullanıcı",
        AuditEntityTypes.Donation => "Bağış",
        AuditEntityTypes.NeedRequest => "İhtiyaç talebi",
        AuditEntityTypes.Allocation => "Tahsis",
        AuditEntityTypes.Delivery => "Teslimat",
        _ => value
    };

    /// <summary>Bir enum'un bütün değerlerini Türkçe adlarıyla döndürür (seçim kutuları için).</summary>
    public static IReadOnlyList<Choice<T>> Choices<T>(Func<T, string> name)
        where T : struct, Enum =>
        Enum.GetValues<T>().Select(value => new Choice<T>(value, name(value))).ToList();
}

/// <summary>Seçim kutusundaki bir değer ve görünen adı.</summary>
internal sealed record Choice<T>(T Value, string Name)
    where T : struct, Enum
{
    public override string ToString() => Name;
}
