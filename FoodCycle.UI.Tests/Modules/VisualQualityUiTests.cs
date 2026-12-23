using FoodCycle.Entities.Allocations;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Modules;

/// <summary>
/// Sunum öncesi görsel kalite düzenlemesinin regresyon testleri (DD-54): dengeli gösterge kartları, tablo sütunlarının sığdığında tabloyu
/// doldurması, bağış listesinin yüksekliği, kesilmeyen süreç notları ve grafiklerde kayıt sayısı birimi. Yalnızca yerleşim sınanır.
/// </summary>
[Trait("Katman", "UI")]
public sealed class VisualQualityUiTests
{
    [Theory]
    [InlineData(8, 4, new[] { 4, 4 })]
    [InlineData(6, 4, new[] { 3, 3 })]
    [InlineData(5, 4, new[] { 3, 2 })]
    [InlineData(5, 2, new[] { 2, 2, 1 })]
    [InlineData(3, 4, new[] { 3 })]
    [InlineData(0, 4, new int[0])]
    public void GenelBakis_Kartlar_SatirlaraDengeliBolunur(int count, int maxColumns, int[] expected) =>
        Assert.Equal(expected, OverviewModule.RowSizes(count, maxColumns));

    [Fact]
    public void Tablo_SutunlarSigiyorsaDoldurur_SigmiyorsaYatayKaydirir() => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var module = new AllocationsModule(app.Context(Firin));
        using var host = Sta.Host(module);
        host.Size = new Size((int)(1900 * module.DeviceDpi / 96f), 800);
        await module.RefreshDataAsync();
        Assert.True(module.View.OptionsView.ColumnAutoWidth);

        host.Width = (int)(800 * module.DeviceDpi / 96f);
        Assert.False(module.View.OptionsView.ColumnAutoWidth);
    });

    [Fact]
    public void Tahsislerim_KendiKurumuVeBosUyariSutunuYerKaplamaz_BilgilerAyrintida() => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var module = new AllocationsModule(app.Context(Firin));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        Assert.False(module.IsColumnVisible(nameof(AllocationRow.DonorOrganization)));
        Assert.False(module.IsColumnVisible(nameof(AllocationRow.OverdueWarning)));
        Assert.True(module.IsColumnVisible(nameof(AllocationRow.RecipientOrganization)));
        Assert.True(module.IsColumnVisible(nameof(AllocationRow.PickupAddress)));
        Assert.Contains(module.Detail!.Detail!.Fields, field => field.Label == "Rezervasyon sonu");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bagislarim_ListeOnceliklidir_EnKucukPenceredeDeKalemSatiriTamGorunur(bool minimumWindow) => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        using var form = Sta.ShowOffscreen(new MainForm(app.Context(Firin)));
        if (minimumWindow)
        {
            form.Size = form.MinimumSize;
        }

        // Pencere gösterilince ilk ekranı kendisi açar; menü geçişi ondan sonra yapılır.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (form.ActiveModule is null && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        await form.ShowModuleAsync("Bağışlarım");
        var module = Assert.IsType<DonationsModule>(form.ActiveModule);

        var (list, items) = module.SplitHeights;
        Assert.True(list > items, $"Liste {list}, kalemler {items}");
        Assert.NotEmpty(module.VisibleItems);
        Assert.True(module.ItemsView.IsRowVisible(0) == DevExpress.XtraGrid.Views.Grid.RowVisibleState.Visible, $"Liste {list}, kalemler {items}");

        // Bağışın tarih ve saklama bilgisi tablodan ayrıntı paneline taşındı.
        Assert.Contains(module.Detail!.Detail!.Fields, field => field.Value.Contains("aklama (beyan)", StringComparison.Ordinal));
    });

    [Fact]
    public void SurecCizelgesi_UzunNotKesilmez_SatirYuksekligiMetneUyar() => Sta.Run(() =>
    {
        TimelineStep[] steps =
        [
            new("Öneri oluşturuldu", TimelineState.Done, new DateTime(2031, 5, 6, 9, 0, 0, DateTimeKind.Local)),
            new("Teklif kabul edildi", TimelineState.Current, null, string.Join(' ', Enumerable.Repeat("uzun açıklama", 20)))
        ];
        using var view = new TimelineView(steps) { Width = 260 };
        var heights = view.RowHeights();
        Assert.True(heights[1] > heights[0] * 2, $"{heights[0]} / {heights[1]}");
        Assert.True(view.Height >= heights.Sum());

        // Panel genişleyince satır kısalır; yükseklik yeniden hesaplanır.
        var narrow = view.Height;
        view.Width = 900;
        Assert.True(view.Height < narrow);
        return Task.CompletedTask;
    });

    [Fact]
    public void Raporlar_GrafikBasligiVeDegeri_KayitSayisiOldugunuYazar()
    {
        Assert.Equal("3 kayıt", BarChart.ValueText(3));
        Assert.All(
            new[] { ReportsModule.StatusChartTitle, ReportsModule.OutcomeChartTitle },
            title =>
            {
                Assert.EndsWith("(kayıt sayısı)", title, StringComparison.Ordinal);
                Assert.DoesNotContain("adet", title, StringComparison.OrdinalIgnoreCase);
            });
    }

    [Fact]
    public void Giris_Aciklamasi_IlkYoneticiIcinDeGecerlidir() => Sta.Run(() =>
    {
        using var app = Production();
        using var login = Sta.ShowOffscreen(new LoginForm(app.Services));
        Assert.DoesNotContain("Yöneticinizin", login.IntroLabel.Text, StringComparison.Ordinal);
        Assert.Contains("e-posta adresi ve parolasıyla", login.IntroLabel.Text, StringComparison.Ordinal);
        return Task.CompletedTask;
    });
}
