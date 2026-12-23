using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.Entities.Food;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Forms;

/// <summary>
/// Pencere oluşturulurken bağlanan tablolarda tarih sütunlarının saatle gösterilmesi. Sütunlar tablo çizilebilir olmadan oluşmadığından
/// biçimlendirme o ana ertelenir; aksi hâlde tarih saatsiz görünür ve örneğin bugünün geçmiş bir saatindeki teslim son tarihi fark edilmez.
/// </summary>
[Trait("Katman", "UI")]
public sealed class GridFormattingUiTests
{
    [Fact]
    public void YeniBagis_KalemListesi_TeslimSonTarihiniSaatleGosterir() => Sta.Run(() =>
    {
        using var app = Demo();
        var deadline = new DateTime(2031, 5, 6, 14, 35, 0, DateTimeKind.Local);
        using var form = Sta.ShowOffscreen(new NewDonationForm(app.Context(Firin)));
        Editors.Select(form.CategoryEdit, FoodCategory.BakeryGoods);
        form.ProductEdit.Text = "Ekmek";
        form.QuantityEdit.Value = 30;
        Editors.Select(form.UnitEdit, Unit.Adet);
        Editors.Select(form.StorageEdit, StorageCondition.Ambient);
        form.DeadlineEdit.EditValue = deadline;

        form.AddItem();

        Assert.Equal("06.05.2031 14:35", CellText(form.ItemsView, nameof(NewDonationForm.ItemRow.DeliveryDeadline)));
        return Task.CompletedTask;
    });

    [Fact]
    public void IslemGecmisi_ZamanSutunuSaatleGosterilir() => Sta.Run(() =>
    {
        var row = new AuditRow { Id = 1, Timestamp = new DateTime(2031, 5, 6, 9, 5, 0), Action = "Oluşturma" };
        using var form = Sta.ShowOffscreen(new HistoryForm("İşlem geçmişi", [row]));

        Assert.Equal("06.05.2031 09:05", CellText(form.View, nameof(AuditRow.Timestamp)));
        return Task.CompletedTask;
    });

    private static string CellText(GridView view, string field)
    {
        var column = view.Columns[field];
        Assert.NotNull(column);
        Assert.Equal(TimeDisplay.DateTimeFormat, column.DisplayFormat.FormatString);
        return view.GetRowCellDisplayText(view.GetRowHandle(0), column);
    }
}
