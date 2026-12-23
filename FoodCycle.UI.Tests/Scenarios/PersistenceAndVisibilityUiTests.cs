using FoodCycle.Business.Accounting;
using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using Microsoft.Data.Sqlite;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Scenarios;

/// <summary>
/// Kayıtların gerçekten yazıldığını, doğru role göründüğünü, süzgeç yüzünden gizlenmediğini ve aynı SQLite dosyası kapatılıp yeniden
/// açıldığında korunduğunu arayüz üzerinden sınar. Arkada gerçek Business servisleri ve geçici klasörde gerçek SQLite dosyası çalışır.
/// </summary>
[Trait("Katman", "UI")]
public sealed class PersistenceAndVisibilityUiTests
{
    [Fact]
    public void Kalicilik_AyniDosyaKapatilipAcilinca_KayitlarDurumlarVeMiktarlarAynidir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = TimeDisplay.ToLocal(app.Time.GetUtcNow().UtcDateTime);
        var dosya = Path.GetFullPath(app.Options.DatabasePath);
        Assert.Equal(dosya, app.Services.DatabaseFile);

        // Her kullanıcı bir kez giriş yapar (parola doğrulaması maliyetlidir); oturumlar senaryo boyunca kullanılır.
        var yoneticiDialog = new RecordingDialogs
        {
            TextAnswer = "Gönüllü aracı arızalandı.",
            CloseFailedAnswer = new CloseFailedDeliveryInput("Gıda alıcıya ulaştırılamadı.", false, null)
        };
        var oturum = new[] { Firin, Asevi, Ogrenci, Gonullu }.ToDictionary(e => e, e => app.Context(e));
        oturum[Yonetici] = app.Context(Yonetici, yoneticiDialog);

        // 1. Bağışçı bağış, 2. iki alıcı kurum ihtiyaç talebi oluşturur (pencerelerden).
        var bagisNo = await BagisOlustur(oturum[Firin], now);
        var asevTalebi = await TalepOlustur(oturum[Asevi], 20, Priority.High, now.AddDays(1));
        app.Time.Advance(TimeSpan.FromMinutes(1));
        var ogrenciTalebi = await TalepOlustur(oturum[Ogrenci], 15, Priority.Medium, now.AddDays(1));

        // 3. Yönetici iki kaydı da görür; her kurum yalnızca kendi talebini, bağışçı kendi bağışını görür; gönüllüye açık görev yoktur.
        Assert.Equal([bagisNo], (await Satirlar(new DonationsModule(oturum[Yonetici]))).Select(r => r.Id));
        Assert.Equal([asevTalebi, ogrenciTalebi], (await Satirlar(new NeedRequestsModule(oturum[Yonetici]))).Select(r => r.Id).Order());
        Assert.Equal([bagisNo], (await Satirlar(new DonationsModule(oturum[Firin]))).Select(r => r.Id));
        Assert.Equal([asevTalebi], (await Satirlar(new NeedRequestsModule(oturum[Asevi]))).Select(r => r.Id));
        Assert.Equal([ogrenciTalebi], (await Satirlar(new NeedRequestsModule(oturum[Ogrenci]))).Select(r => r.Id));
        Assert.Empty(await Satirlar(new OpenTasksModule(oturum[Gonullu])));

        // 4. Eşleştirme: 20 + 10. Aşevi tahsisi teslim edilir; Öğrenci Merkezi tahsisi teslim alındıktan sonra başarısız olarak kapatılır.
        var eslestirme = new MatchingModule(oturum[Yonetici]);
        using (Sta.Host(eslestirme))
        {
            await eslestirme.RunMatchingAsync();
            Assert.Equal([20m, 10m], eslestirme.Rows.Select(r => r.Quantity));
        }

        var asevTahsisi = await KabulEt(oturum[Asevi]);
        var ogrenciTahsisi = await KabulEt(oturum[Ogrenci]);
        await Ustlen(oturum[Gonullu], asevTahsisi);
        await Ustlen(oturum[Gonullu], ogrenciTahsisi);

        var gorevler = new AllocationsModule(oturum[Gonullu]);
        using (Sta.Host(gorevler))
        {
            await gorevler.RefreshDataAsync();
            gorevler.Select(asevTahsisi);
            await gorevler.PickUpAsync(gorevler.SelectedRow!);
            gorevler.Select(asevTahsisi);
            await gorevler.DropOffAsync(gorevler.SelectedRow!);
            gorevler.Select(ogrenciTahsisi);
            await gorevler.PickUpAsync(gorevler.SelectedRow!);
        }

        var onay = new AllocationsModule(oturum[Asevi]);
        using (Sta.Host(onay))
        {
            await onay.RefreshDataAsync();
            onay.Select(asevTahsisi);
            await onay.ConfirmAsync(onay.SelectedRow!);
        }

        var yonetim = new AllocationsModule(oturum[Yonetici]);
        using (Sta.Host(yonetim))
        {
            await yonetim.RefreshDataAsync();
            yonetim.Select(ogrenciTahsisi);
            await yonetim.ReportProblemAsync(yonetim.SelectedRow!);
            yonetim.Select(ogrenciTahsisi);
            await yonetim.CloseFailedAsync(yonetim.SelectedRow!);
        }

        Assert.Empty(yoneticiDialog.Errors);

        // 5. Ekranlar ve rapor beklenen değerleri gösterir.
        var once = await Durum(oturum[Yonetici]);
        Assert.Contains($"tahsis {asevTahsisi}: Teslim edildi 20", once);
        Assert.Contains($"tahsis {ogrenciTahsisi}: Teslim başarısız 10", once);
        Assert.Contains($"kalem: toplam 30, kullanılabilir 0, rezerve 0, teslim 20, başarısız 10", once);
        Assert.Contains($"talep {asevTalebi}: Kapandı, istenen 20, teslim 20, başarısız 0, karşılanmamış 0", once);
        Assert.Contains($"talep {ogrenciTalebi}: Açık, istenen 15, teslim 0, başarısız 10, karşılanmamış 15", once);
        Assert.Contains("rapor: onaylı 1 (20), onay bekleyen 0, başarısız 1", once);

        // 6–8. Uygulama kapatılır (bağlantılar havuzlanmaz; her iş birimi bağlantısını kapatır) ve aynı dosyayla yeniden açılır.
        var yeniden = app.Reopen();
        Assert.Equal(dosya, yeniden.DatabaseFile);
        Assert.Empty(yeniden.NewDemoCredentials);
        var yoneticiYeniden = yeniden.Authentication.Login(Yonetici, app.PasswordOf(Yonetici));   // parola özeti de dosyadan okunur
        Assert.True(yoneticiYeniden.IsSuccess, yoneticiYeniden.Error?.Message);
        Assert.Equal(once, await Durum(new UiContext(yeniden, yoneticiYeniden.Value, new RecordingDialogs())));
    });

    [Fact]
    public void YeniBagis_SuzgecKaydiGizlerken_TumuSecilirVeYeniKayitSeciliGelir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = app.Time.GetUtcNow().UtcDateTime;
        var dialogs = new RecordingDialogs();
        var firin = app.Context(Firin, dialogs);
        var ilk = BagisServisle(app, firin.ActorId, now).Id;
        var module = new DonationsModule(firin);
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        var tamamlandi = DisplayNames.Of(DonationDisplayStatus.Completed);
        Assert.True(module.ApplyFilter(tamamlandi));
        Assert.Equal($"0 / 1 kayıt · süzgeç: {tamamlandi}", module.CountLabel.Text);

        var yeni = 0;
        dialogs.NewDonationAction = () =>
        {
            yeni = BagisServisle(app, firin.ActorId, now).Id;
            return true;
        };
        await module.CreateDonationAsync();

        Assert.Equal(GridModule<DonationRow>.AllFilterText, module.ActiveFilter);
        Assert.Equal([ilk, yeni], module.Rows.Select(r => r.Id).Order());
        Assert.Equal(yeni, module.SelectedRow!.Id);
        Assert.Equal("2 kayıt", module.CountLabel.Text);
        Assert.Equal("Bağış kaydedildi.", module.StatusLabel.Text);
    });

    [Fact]
    public void MenudenAcilis_GenelBakistanSecilenSuzgeciTemizler() => Sta.Run(async () =>
    {
        using var app = Demo();
        using var form = Sta.ShowOffscreen(new MainForm(app.Context(Yonetici)));
        const string ekran = "Tahsisler ve teslimatlar";
        for (var bekle = 0; form.ActiveModule is null && bekle < 500; bekle++)
        {
            await Task.Delay(10);   // ilk ekran (genel bakış) pencere gösterildikten sonra açılır
        }

        Assert.IsType<OverviewModule>(form.ActiveModule);

        await form.ShowModuleAsync(ekran, AllocationsModule.PendingFilterText);
        var module = Assert.IsType<AllocationsModule>(form.ActiveModule);
        Assert.Equal(AllocationsModule.PendingFilterText, module.ActiveFilter);

        await form.ShowModuleAsync("Bağışlar");
        await form.ShowModuleAsync(ekran);
        Assert.Same(module, form.ActiveModule);
        Assert.Equal(GridModule<AllocationRow>.AllFilterText, module.ActiveFilter);
    });

    [Fact]
    public void ReddedilenBagis_KaydedildiDenmez_VeriTabaninaYazilmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = TimeDisplay.ToLocal(app.Time.GetUtcNow().UtcDateTime);
        var firin = app.Context(Firin);
        using (var form = Sta.ShowOffscreen(new NewDonationForm(firin)))
        {
            KalemDoldur(form, now);
            form.DeadlineEdit.EditValue = now.AddDays(-1);   // geçmiş son teslim zamanı: Business reddeder
            form.AddItem();
            await form.SaveAsync();
            Assert.False(string.IsNullOrEmpty(form.ErrorLabel.Text));
            Assert.Null(form.CreatedDonation);
            Assert.NotEqual(DialogResult.OK, form.DialogResult);
        }

        var dialogs = new RecordingDialogs { NewDonationAnswer = false };
        var module = new DonationsModule(app.Context(Firin, dialogs));
        using (Sta.Host(module))
        {
            await module.CreateDonationAsync();
            Assert.NotEqual("Bağış kaydedildi.", module.StatusLabel.Text);
        }

        Assert.Empty(await Satirlar(new DonationsModule(new UiContext(app.Reopen(), app.Login(Firin), new RecordingDialogs()))));
    });

    [Fact]
    public void YazmaKilidiAlinamayinca_BagisKaydedilmez_HataGosterilir_DosyadaKayitYoktur() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = TimeDisplay.ToLocal(app.Time.GetUtcNow().UtcDateTime);
        using var form = Sta.ShowOffscreen(new NewDonationForm(app.Context(Firin)));
        KalemDoldur(form, now);
        form.AddItem();

        // Başka bir süreç dosyanın yazma kilidini tutar; uygulamanın yazma iş birimi bekleme süresi sonunda başarısız olur.
        using (var kilit = new SqliteConnection($"Data Source={app.Options.DatabasePath};Pooling=False"))
        {
            kilit.Open();
            using (var komut = kilit.CreateCommand())
            {
                komut.CommandText = "BEGIN IMMEDIATE;";
                komut.ExecuteNonQuery();
            }

            await form.SaveAsync();
            using var geriAl = kilit.CreateCommand();
            geriAl.CommandText = "ROLLBACK;";
            geriAl.ExecuteNonQuery();
        }

        Assert.Null(form.CreatedDonation);
        Assert.NotEqual(DialogResult.OK, form.DialogResult);
        Assert.StartsWith("Veri tabanı şu anda meşgul.", form.ErrorLabel.Text, StringComparison.Ordinal);
        Assert.Empty(await Satirlar(new DonationsModule(new UiContext(app.Reopen(), app.Login(Firin), new RecordingDialogs()))));
    });

    [Fact]
    public void GirisVeAnaPencere_AcikVeriTabaniDosyasiniGosterir() => Sta.Run(() =>
    {
        using var app = Demo();
        var dosya = Path.GetFullPath(app.Options.DatabasePath);
        using (var login = Sta.ShowOffscreen(new LoginForm(app.Services)))
        {
            Assert.Contains("Dosya: " + dosya, login.DatabaseLabel.Text, StringComparison.Ordinal);
        }

        using var main = Sta.ShowOffscreen(new MainForm(app.Context(Yonetici)));
        // Varsayılan görünüm kısadır (tür, dosya adı, klasör adı); tam yol istenince gösterilir.
        var kisa = $"Demo veri tabanı: {Path.GetFileName(dosya)} ({Path.GetFileName(Path.GetDirectoryName(dosya))})";
        Assert.EndsWith(kisa, main.StatusText.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(dosya, main.StatusText.Text, StringComparison.Ordinal);
        Assert.Equal(dosya, main.DatabasePathLink.ToolTip);
        main.ShowDatabasePath(true);
        Assert.EndsWith("Demo veri tabanı: " + dosya, main.StatusText.Text, StringComparison.Ordinal);
        main.ShowDatabasePath(false);
        Assert.EndsWith(kisa, main.StatusText.Text, StringComparison.Ordinal);
        return Task.CompletedTask;
    });

    private static void KalemDoldur(NewDonationForm form, DateTime now)
    {
        Editors.Select(form.CategoryEdit, FoodCategory.BakeryGoods);
        form.ProductEdit.Text = "Ekmek";
        form.QuantityEdit.Value = 30;
        Editors.Select(form.UnitEdit, Unit.Adet);
        Editors.Select(form.StorageEdit, StorageCondition.Ambient);
        form.ShelfStableEdit.Checked = true;
        form.ExpiryEdit.EditValue = now.AddDays(3);
        form.DeadlineEdit.EditValue = now.AddDays(2);
    }

    private static async Task<int> BagisOlustur(UiContext context, DateTime now)
    {
        using var form = Sta.ShowOffscreen(new NewDonationForm(context));
        KalemDoldur(form, now);
        form.AddItem();
        await form.SaveAsync();
        Assert.True(string.IsNullOrEmpty(form.ErrorLabel.Text), form.ErrorLabel.Text);
        return form.CreatedDonation!.Id;
    }

    private static DonationView BagisServisle(UiTestApp app, int donorId, DateTime nowUtc)
    {
        var result = app.Services.Donations.CreateDonation(donorId,
        [
            new DonationItemInput(FoodCategory.BakeryGoods, "Simit", 10, Unit.Adet, nowUtc.AddDays(3), nowUtc.AddDays(2),
                StorageCondition.Ambient, true, null)
        ]);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private static async Task<int> TalepOlustur(UiContext context, decimal miktar, Priority oncelik, DateTime sonTarih)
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
        return form.CreatedNeed!.Id;
    }

    private static async Task<int> KabulEt(UiContext kurum)
    {
        var module = new AllocationsModule(kurum);
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        var teklif = Assert.Single(module.Rows);
        module.Select(teklif.Id);
        await module.AcceptAsync(module.SelectedRow!);
        Assert.Equal(AllocationStatus.Accepted, Assert.Single(module.Rows).Status);
        return teklif.Id;
    }

    private static async Task Ustlen(UiContext gonullu, int tahsisNo)
    {
        var module = new OpenTasksModule(gonullu);
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        await module.ClaimAsync(module.Rows.Single(r => r.Id == tahsisNo));
    }

    private static async Task<IReadOnlyList<TRow>> Satirlar<TRow>(GridModule<TRow> module)
        where TRow : class
    {
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        return module.Rows;
    }

    /// <summary>Yöneticinin ekranlarından ve raporundan okunan, karşılaştırılabilir durum özeti.</summary>
    private static async Task<List<string>> Durum(UiContext context)
    {
        var services = context.Services;
        var durum = new List<string>();
        foreach (var bagis in await Satirlar(new DonationsModule(context)))
        {
            durum.Add($"bağış {bagis.Id}: {bagis.Status}");
            durum.AddRange(bagis.Items.Select(k =>
                $"kalem: toplam {k.Total:0.##}, kullanılabilir {k.Available:0.##}, rezerve {k.Active:0.##}, teslim {k.Delivered:0.##}, başarısız {k.DeliveryFailed:0.##}"));
        }

        durum.AddRange((await Satirlar(new NeedRequestsModule(context))).OrderBy(t => t.Id).Select(t =>
            $"talep {t.Id}: {t.Status}, istenen {t.Requested:0.##}, teslim {t.Delivered:0.##}, başarısız {t.DeliveryFailed:0.##}, karşılanmamış {t.Unmet:0.##}"));
        durum.AddRange((await Satirlar(new AllocationsModule(context))).OrderBy(a => a.Id).Select(a =>
            $"tahsis {a.Id}: {a.StatusText} {a.Quantity:0.##}"));

        var rapor = new ReportsModule(context);
        using (Sta.Host(rapor))
        {
            await rapor.RefreshDataAsync();
            var r = rapor.Report!;
            durum.Add($"rapor: onaylı {r.ConfirmedDeliveries.Count} ({r.ConfirmedDeliveries.Sum(d => d.Quantity):0.##}), "
                + $"onay bekleyen {r.AwaitingConfirmationCount}, başarısız {r.DeliveryFailedCount}");
        }

        var olaylar = services.AuditLog.ListEvents(context.ActorId);
        Assert.True(olaylar.IsSuccess);
        durum.Add($"işlem geçmişi: {olaylar.Value.Count} olay");
        return durum;
    }
}
