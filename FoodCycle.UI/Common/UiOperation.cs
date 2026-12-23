using System.Runtime.CompilerServices;

namespace FoodCycle.UI.Common;

/// <summary>
/// Servis çağrısını arka plan iş parçacığında çalıştırır; süre boyunca ilgili denetim kapalıdır ve bekleme imleci gösterilir. Böylece kilit
/// beklerken arayüz donmaz ve aynı düğmeye ikinci kez basılarak çift kayıt oluşturulamaz. Sonuç arayüz iş parçacığına döner. Aynı denetim
/// üzerinde iç içe veya üst üste binen işlemler sayılır; denetim yalnızca son işlem bittiğinde ilk işlemden önceki durumuna döner.
/// </summary>
internal static class UiOperation
{
    private static readonly ConditionalWeakTable<Control, BusyState> States = new();

    public static async Task<T> RunAsync<T>(Control busyControl, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(busyControl);
        ArgumentNullException.ThrowIfNull(work);
        var state = States.GetValue(busyControl, _ => new BusyState());
        if (state.Count++ == 0)
        {
            state.WasEnabled = busyControl.Enabled;
            busyControl.Enabled = false;
            busyControl.UseWaitCursor = true;
        }

        try
        {
            return await Task.Run(work).ConfigureAwait(true);
        }
        finally
        {
            if (--state.Count == 0 && !busyControl.IsDisposed)
            {
                busyControl.Enabled = state.WasEnabled;
                busyControl.UseWaitCursor = false;
            }
        }
    }

    /// <summary>Denetimin bekleyen işlem sayısı ve ilk işlemden önceki etkinlik durumu (yalnızca arayüz iş parçacığında kullanılır).</summary>
    private sealed class BusyState
    {
        public int Count { get; set; }

        public bool WasEnabled { get; set; }
    }
}
