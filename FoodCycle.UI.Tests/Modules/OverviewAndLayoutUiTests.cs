using DevExpress.XtraEditors;
using FoodCycle.Business.Reporting;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Modules;

/// <summary>
/// Görsel yenilemenin regresyon testleri: rol başlangıç ekranı ("Genel bakış") sayılarını Business raporundan alır ve veri tabanına yazmaz; tablo
/// ekranlarının araç çubuğu kayıt sayısını gösterir; açıklama kutusu form alanlarını örtmez; birincil düğmenin simgesi beyaza döner.
/// </summary>
[Trait("Katman", "UI")]
public sealed class OverviewAndLayoutUiTests
{
    [Fact]
    public void GenelBakis_YoneticiKartlari_RaporlaAyniSayilariGosterir_VeVeriTabaninaYazmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        var admin = app.Login(Yonetici).UserId;
        var eventsBefore = app.Services.AuditLog.ListEvents(admin).Value.Count;

        var module = new OverviewModule(app.Context(Yonetici), _ => Task.CompletedTask);
        using (Sta.Host(module))
        {
            await module.RefreshDataAsync();
            Assert.Contains("Son güncelleme", module.StatusLabel.Text, StringComparison.Ordinal);
        }

        var report = app.Services.Reports.GetReport(admin, ReportPeriod.All).Value;
        var tiles = module.Tiles.ToDictionary(tile => tile.Caption, tile => tile.Value);
        Assert.Equal(report.DonationCount, tiles["Bağış"]);
        Assert.Equal(report.Needs.Count(need => need.Status == NeedRequestStatus.Open), tiles["Açık ihtiyaç talebi"]);
        Assert.Equal(1, tiles["Yanıt bekleyen teklif"]);
        Assert.Equal(0, tiles["Onaylı teslimat"]);
        Assert.Equal(report.UserCounts.Sum(row => row.Active), tiles["Aktif kullanıcı"]);
        Assert.Equal(("Önerildi", "1 tahsis"), Assert.Single(module.StatusLines));

        // Salt okunur: işlem geçmişi ve tahsis durumu değişmez.
        Assert.Equal(eventsBefore, app.Services.AuditLog.ListEvents(admin).Value.Count);
        var row = Assert.Single(app.Services.AllocationQueries.ListAllocations(admin).Value, a => a.Id == allocationId);
        Assert.Equal(AllocationStatus.Proposed, row.Status);
    });

    [Theory]
    [InlineData(Firin, new[] { "Bağışlarım", "Kullanılabilir ürün", "Yanıt bekleyen teklif", "Onay bekleyen teslimat", "Onaylı teslimat", "Teslim başarısız" })]
    [InlineData(Asevi, new[] { "Açık talebim", "Yanıt bekleyen teklif", "Onay bekleyen teslimat", "Onaylı teslimat", "Teslim başarısız" })]
    [InlineData(Gonullu, new[] { "Açık görev", "Görevlerim", "Yoldaki gıda", "Onay bekleyen teslimat", "Onaylı teslimat" })]
    public void GenelBakis_RoleOzguKartlarGosterir_HepsiDoldurulur(string email, string[] expectedTiles) => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var module = new OverviewModule(app.Context(email), _ => Task.CompletedTask);
        using (Sta.Host(module))
        {
            await module.RefreshDataAsync();
        }

        Assert.Equal(expectedTiles, module.Tiles.Select(tile => tile.Caption));
        Assert.All(module.Tiles, tile => Assert.NotNull(tile.Value));
        if (email == Gonullu)
        {
            var open = app.Services.AllocationQueries.ListOpenDeliveryTasks(app.Login(Gonullu).UserId).Value.Count;
            Assert.Equal(open, module.Tiles.Single(tile => tile.Caption == "Açık görev").Value);
        }
    });

    [Fact]
    public void GenelBakis_KartaTiklamak_IlgiliEkraniAcar() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new MainForm(app.Context(Firin)));
        await form.ShowModuleAsync(OverviewModule.MenuText);
        var overview = Assert.IsType<OverviewModule>(form.ActiveModule);
        await overview.RefreshDataAsync();

        var tile = FindAll<Control>(overview).Single(control => control.AccessibleName == "Bağışlarım");
        tile.GetType().GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(tile, [EventArgs.Empty]);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (form.ActiveModule is not DonationsModule && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.Equal("Bağışlarım", form.ActiveModule!.Title);
    });

    [Fact]
    public void TabloEkrani_KayitSayisiniVeYenileDugmesiniGosterir() => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var module = new AllocationsModule(app.Context(Yonetici));
        using (Sta.Host(module))
        {
            await module.RefreshDataAsync();
            Assert.Equal("1 kayıt", module.CountLabel.Text);
            var refresh = Assert.IsType<SimpleButton>(module.FindAction("Yenile"));
            Assert.True(refresh.Enabled);
        }
    });

    [Fact]
    public void YeniKullaniciFormu_AciklamaKutusu_RolAlaniniOrtmez() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new NewUserForm(app.Context(Yonetici)));
        await Task.Yield();
        var callout = FindAll<Callout>(form).Single();
        var calloutBottom = form.PointToClient(callout.PointToScreen(new Point(0, callout.NeededHeight))).Y;
        var roleTop = form.PointToClient(form.RoleEdit.PointToScreen(Point.Empty)).Y;
        Assert.True(callout.NeededHeight > 0);
        Assert.True(calloutBottom <= roleTop, $"Açıklama kutusu {calloutBottom}, rol alanı {roleTop}");
    });

    [Fact]
    public void BirincilDugme_SimgesiBeyazaDoner_IletiKutusuMetniTasir() => Sta.Run(() =>
    {
        var button = Ui.Button("Kaydet", icon: Icons.Check);
        var green = button.ImageOptions.SvgImage;
        Ui.RecolorIcon(button, Color.White);
        Assert.NotSame(green, button.ImageOptions.SvgImage);
        Assert.Same(Icons.Get(Icons.Check, Color.White), button.ImageOptions.SvgImage);

        var note = Ui.Note("Deneme açıklaması", CalloutKind.Warning);
        Assert.Equal("Deneme açıklaması", note.Text);
        return Task.CompletedTask;
    });

    private static IEnumerable<T> FindAll<T>(Control root)
        where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }
}
