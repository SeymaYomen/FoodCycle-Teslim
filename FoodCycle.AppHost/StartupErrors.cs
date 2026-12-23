using System.Data.Common;
using FoodCycle.DataAccess.Abstractions;

namespace FoodCycle.AppHost;

/// <summary>
/// Veri tabanı açılırken oluşan, kullanıcının giderebileceği hataların iletisi. Bilinmeyen hatalar için <c>null</c> döner; bunlar genel hata
/// yakalayıcıya bırakılır.
/// </summary>
internal static class StartupErrors
{
    internal const string UnreadableDatabase =
        "Veri tabanı dosyası okunamadı: dosya bozuk veya bir FoodCycle veri tabanı değil. Dosya değiştirilmedi. "
        + "Yedekten geri yükleme için docs/DATABASE.md §8'e bakın.";

    public static string? MessageFor(Exception exception) => exception switch
    {
        // SQLite'ın kendi iletisi İngilizce ve tekniktir; kullanıcıya sabit Türkçe metin gösterilir, ayrıntı teşhis kaydına yazılır.
        DbException => UnreadableDatabase,

        // DataAccess ve başlatma seçeneklerinin iletileri Türkçedir ve gizli bilgi içermez.
        ArgumentException or InvalidOperationException or StoreBusyException or IOException or UnauthorizedAccessException => exception.Message,
        _ => null
    };
}
