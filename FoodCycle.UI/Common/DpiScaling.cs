namespace FoodCycle.UI.Common;

/// <summary>96 DPI'ya göre yazılmış sabit boyutları denetimin ekran ölçeğine göre büyütür.</summary>
internal static class DpiScaling
{
    private const float DesignDpi = 96f;

    /// <summary>Ölçek %100'den farklıysa denetimi ve alt denetimlerini ölçekler; ölçekleme yapıldıysa <c>true</c> döner.</summary>
    public static bool Apply(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        var factor = control.DeviceDpi / DesignDpi;
        if (Math.Abs(factor - 1f) < 0.01f)
        {
            return false;
        }

        control.Scale(new SizeF(factor, factor));
        return true;
    }
}
