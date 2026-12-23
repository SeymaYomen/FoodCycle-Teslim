using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Scenarios;

/// <summary>
/// Kabul senaryosu (AT-01) arayüz üzerinden: pencerelerdeki alanlar doldurulur, düğme işlemleri çağrılır; arkada gerçek Business
/// servisleri ve gerçek SQLite dosyası çalışır. Fırın 30 ekmek; Aşevi 20, Öğrenci Merkezi 15 ister → 20 + 10 önerilir → kabul → teslim → onay.
/// Sonuç: onaylı teslim 30, Aşevi kalan 0, Öğrenci Merkezi kalan 5, kullanılabilir ekmek 0; uygulama yeniden açılınca aynı.
/// </summary>
[Trait("Katman", "UI")]
public sealed class AcceptanceScenarioUiTests
{
    [Fact]
    public void AT01_ArayuzdenBastanSonaKabulSenaryosu() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = TimeDisplay.ToLocal(app.Time.GetUtcNow().UtcDateTime);

        // 1. Bağışçı: yeni bağış penceresinden 30 adet ekmek.
        var firin = app.Context(Firin);
        using (var form = Sta.ShowOffscreen(new NewDonationForm(firin)))
        {
            Editors.Select(form.CategoryEdit, FoodCategory.BakeryGoods);
            form.ProductEdit.Text = "Ekmek";
            form.QuantityEdit.Value = 30;
            Editors.Select(form.UnitEdit, Unit.Adet);
            Editors.Select(form.StorageEdit, StorageCondition.Ambient);
            form.ShelfStableEdit.Checked = true;
            form.ExpiryEdit.EditValue = now.AddDays(3);
            form.DeadlineEdit.EditValue = now.AddDays(2);
            form.AddItem();
            Assert.Single(form.Items);
            await form.SaveAsync();
            Assert.True(string.IsNullOrEmpty(form.ErrorLabel.Text), form.ErrorLabel.Text);
            Assert.NotNull(form.CreatedDonation);
        }

        // 2. Alıcı kurumlar: Aşevi 20 (yüksek), Öğrenci Merkezi 15 (orta).
        await TalepOlustur(app.Context(Asevi), 20, Priority.High, now.AddDays(1));
        app.Time.Advance(TimeSpan.FromMinutes(1));
        await TalepOlustur(app.Context(Ogrenci), 15, Priority.Medium, now.AddDays(1));

        // 3. Admin: eşleştirme ekranı 20 + 10 önerir.
        var yonetici = app.Context(Yonetici);
        var matching = new MatchingModule(yonetici);
        using (Sta.Host(matching))
        {
            await matching.RunMatchingAsync();
            Assert.Equal("2 öneri oluşturuldu.", matching.Summary);
            Assert.Equal([20m, 10m], matching.Rows.Select(r => r.Quantity));
            Assert.Equal(["Umut Aşevi", "Öğrenci Merkezi"], matching.Rows.Select(r => r.RecipientOrganization));
            Assert.All(matching.Rows, r => Assert.Equal("Ekmek", r.ProductName));
        }

        // 4. Her iki kurum kendi teklifini kabul eder; gönüllü üstlenir, teslim alır, bırakır; kurum onaylar.
        foreach (var kurum in new[] { Asevi, Ogrenci })
        {
            var alici = new AllocationsModule(app.Context(kurum));
            int tahsisNo;
            using (Sta.Host(alici))
            {
                await alici.RefreshDataAsync();
                var teklif = Assert.Single(alici.Rows);
                tahsisNo = teklif.Id;
                Assert.True(alici.Select(tahsisNo));
                Assert.True(alici.FindAction(AllocationsModule.AcceptText)!.Enabled);
                Assert.False(alici.FindAction(AllocationsModule.ConfirmText)!.Enabled);
                await alici.AcceptAsync(alici.SelectedRow!);
                Assert.Equal(AllocationStatus.Accepted, Assert.Single(alici.Rows).Status);
            }

            var gonullu = app.Context(Gonullu);
            var acik = new OpenTasksModule(gonullu);
            using (Sta.Host(acik))
            {
                await acik.RefreshDataAsync();
                var gorev = Assert.Single(acik.Rows);
                Assert.Equal(tahsisNo, gorev.Id);
                Assert.Null(gorev.PickupAddress);   // DD-49: adres görev üstlenildikten sonra verilir
                await acik.ClaimAsync(gorev);
                Assert.Empty(acik.Rows);
            }

            var gorevlerim = new AllocationsModule(gonullu);
            using (Sta.Host(gorevlerim))
            {
                await gorevlerim.RefreshDataAsync();
                gorevlerim.Select(tahsisNo);
                Assert.False(string.IsNullOrEmpty(gorevlerim.SelectedRow!.PickupAddress));
                Assert.False(string.IsNullOrEmpty(gorevlerim.SelectedRow!.DropOffAddress));
                await gorevlerim.PickUpAsync(gorevlerim.SelectedRow!);
                gorevlerim.Select(tahsisNo);
                Assert.Equal(AllocationStatus.PickedUp, gorevlerim.SelectedRow!.Status);
                await gorevlerim.DropOffAsync(gorevlerim.SelectedRow!);
                gorevlerim.Select(tahsisNo);
                Assert.Equal(AllocationStatus.AwaitingConfirmation, gorevlerim.SelectedRow!.Status);
            }

            var onay = new AllocationsModule(app.Context(kurum));
            using (Sta.Host(onay))
            {
                await onay.RefreshDataAsync();
                onay.Select(tahsisNo);
                Assert.True(onay.FindAction(AllocationsModule.ConfirmText)!.Enabled);
                await onay.ConfirmAsync(onay.SelectedRow!);
                Assert.Equal(AllocationStatus.Delivered, Assert.Single(onay.Rows).Status);
            }
        }

        // 5. Sonuç ekranları ve yeniden açılış.
        await SonucuDogrula(app.Services, app);
        var yeniden = app.Reopen();
        Assert.Empty(yeniden.NewDemoCredentials);
        await SonucuDogrula(yeniden, app);
    });

    private static async Task TalepOlustur(UiContext context, decimal miktar, Priority oncelik, DateTime sonTarih)
    {
        using var form = Sta.ShowOffscreen(new NewNeedRequestForm(context));
        Editors.Select(form.CategoryEdit, FoodCategory.BakeryGoods);
        form.ProductEdit.Text = "ekmek";
        form.QuantityEdit.Value = miktar;
        Editors.Select(form.UnitEdit, Unit.Adet);
        Editors.Select(form.PriorityEdit, oncelik);
        form.RequiredByEdit.EditValue = sonTarih;
        Editors.Select(form.StorageEdit, StorageCondition.Ambient);
        await form.SaveAsync();
        Assert.True(string.IsNullOrEmpty(form.ErrorLabel.Text), form.ErrorLabel.Text);
        Assert.NotNull(form.CreatedNeed);
    }

    private static async Task SonucuDogrula(AppServices services, UiTestApp app)
    {
        var bagislar = new DonationsModule(new UiContext(services, app.Login(Firin), new RecordingDialogs()));
        using (Sta.Host(bagislar))
        {
            await bagislar.RefreshDataAsync();
            var kalem = Assert.Single(Assert.Single(bagislar.Rows).Items);
            Assert.Equal(0m, kalem.Available);
            Assert.Equal(30m, kalem.Delivered);
            Assert.Equal(0m, kalem.Active);
            Assert.Equal("Tamamlandı", bagislar.Rows[0].Status);
            Assert.Same(bagislar.Rows[0].Items, bagislar.VisibleItems);
        }

        Assert.Equal((0m, "Kapandı"), await TalepDurumu(services, app, Asevi));
        Assert.Equal((5m, "Açık"), await TalepDurumu(services, app, Ogrenci));

        // Yöneticinin "Genel bakış" ekranı aynı sonucu özetler (demo senaryosu adım 12).
        var genel = new OverviewModule(new UiContext(services, app.Login(Yonetici), new RecordingDialogs()), _ => Task.CompletedTask);
        using (Sta.Host(genel))
        {
            await genel.RefreshDataAsync();
            var kartlar = genel.Tiles.ToDictionary(tile => tile.Caption, tile => tile.Value);
            Assert.Equal(1, kartlar["Bağış"]);
            Assert.Equal(1, kartlar["Açık ihtiyaç talebi"]);
            Assert.Equal(2, kartlar["Onaylı teslimat"]);
            Assert.Equal(0, kartlar["Teslim başarısız"]);
            Assert.Equal(("Teslim edildi", "2 tahsis"), Assert.Single(genel.StatusLines));
        }
    }

    private static async Task<(decimal Unmet, string Status)> TalepDurumu(AppServices services, UiTestApp app, string email)
    {
        var module = new NeedRequestsModule(new UiContext(services, app.Login(email), new RecordingDialogs()));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        var talep = Assert.Single(module.Rows);
        return (talep.Unmet, talep.Status);
    }
}
