using DevExpress.XtraEditors;
using FoodCycle.UI.Common;

namespace FoodCycle.UI.Forms;

/// <summary>
/// Uygulama pencerelerinin ortak tabanı. Pencere ve denetim boyutları 96 DPI'ya göre yazılmıştır; yazı tipleri Windows ekran ölçeğiyle
/// (ör. %125, %150) kendiliğinden büyür. Pencere yüklenirken sabit boyutlar da aynı oranda büyütülür; böylece alanlar pencereden taşmaz.
/// </summary>
internal abstract class FoodCycleForm : XtraForm
{
    protected FoodCycleForm()
    {
        // Pencereler kodla kurulur; WinForms'un otomatik ölçeklemesi yerine yüklemede tek ve açık bir ölçekleme yapılır (çift ölçekleme olmaz).
        AutoScaleMode = AutoScaleMode.None;
        IconOptions.SvgImage = Icons.AppIcon();
    }

    protected override void OnLoad(EventArgs e)
    {
        if (DpiScaling.Apply(this) && StartPosition == FormStartPosition.CenterScreen)
        {
            CenterToScreen();
        }

        base.OnLoad(e);
    }
}
