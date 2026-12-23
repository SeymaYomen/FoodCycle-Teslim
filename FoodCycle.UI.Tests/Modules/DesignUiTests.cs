using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Modules;

/// <summary>
/// Tasarım iyileştirmeleri: teslimat süreç çizelgesi, durum tonları, ayrıntı paneli, durum süzgeçleri, yöneticinin dikkat listesi, menü
/// seçim rengi, bağış kaydı özeti ve zorunlu alan işaretleri. Çizelge ve ayrıntılar yalnızca kayıtlı değerleri gösterir; Business değişmez.
/// </summary>
[Trait("Katman", "UI")]
public sealed class DesignUiTests
{
    private static readonly DateTime T0 = new(2031, 5, 6, 9, 0, 0, DateTimeKind.Local);

    private static AllocationRow Row(AllocationStatus status, int doneSteps, DateTime? endedAt = null, bool overdue = false) => new()
    {
        Id = 7,
        Status = status,
        StatusText = DisplayNames.Of(status),
        CreatedAt = T0,
        AcceptedAt = doneSteps >= 2 ? T0.AddHours(1) : null,
        AssignedAt = doneSteps >= 3 ? T0.AddHours(2) : null,
        PickedUpAt = doneSteps >= 4 ? T0.AddHours(3) : null,
        DroppedOffAt = doneSteps >= 5 ? T0.AddHours(4) : null,
        ConfirmedAt = doneSteps >= 6 ? T0.AddHours(5) : null,
        EndedAt = endedAt,
        IsOverdueUnprocessed = overdue
    };

    [Fact]
    public void Cizelge_TeslimEdilen_AltiAdimTamamlandi_ZamanlariKayitlardanGelir()
    {
        var steps = DeliveryTimeline.For(Row(AllocationStatus.Delivered, 6));

        Assert.Equal(6, steps.Count);
        Assert.All(steps, step => Assert.Equal(TimelineState.Done, step.State));
        Assert.Equal(Enumerable.Range(0, 6).Select(hour => (DateTime?)T0.AddHours(hour)), steps.Select(step => step.Time));
    }

    [Fact]
    public void Cizelge_Onerilen_IlkAdimTamam_SiradakiBekleniyor_KalanlarIleride_ZamanUydurulmaz()
    {
        var steps = DeliveryTimeline.For(Row(AllocationStatus.Proposed, 1));

        Assert.Equal(
            [TimelineState.Done, TimelineState.Current, TimelineState.Pending, TimelineState.Pending, TimelineState.Pending, TimelineState.Pending],
            steps.Select(step => step.State));
        Assert.Equal(DeliveryTimeline.WaitingNote, steps[1].Note);
        Assert.All(steps.Skip(1), step => Assert.Null(step.Time));
    }

    [Fact]
    public void Cizelge_SuresiDolmusIslenmemis_SiradakiAdimdaSureNotu()
    {
        var steps = DeliveryTimeline.For(Row(AllocationStatus.Accepted, 2, overdue: true));

        Assert.Equal(TimelineState.Current, steps[2].State);
        Assert.Equal(DeliveryTimeline.OverdueNote, steps[2].Note);
        Assert.Contains("Süresi doldu", DeliveryTimeline.NextStep(Row(AllocationStatus.Accepted, 2, overdue: true)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AllocationStatus.Rejected, 1, "Teklif reddedildi", false)]
    [InlineData(AllocationStatus.Cancelled, 2, "Tahsis iptal edildi", false)]
    [InlineData(AllocationStatus.Expired, 3, "Rezervasyon süresi doldu", false)]
    [InlineData(AllocationStatus.DeliveryFailed, 4, "Teslimat başarısız olarak kapatıldı", true)]
    public void Cizelge_AlternatifSon_DogrusalBasariYoluGibiGosterilmez(AllocationStatus status, int done, string endLabel, bool failed)
    {
        var ended = T0.AddHours(9);
        var steps = DeliveryTimeline.For(Row(status, done, ended));

        Assert.All(steps.Take(done), step => Assert.Equal(TimelineState.Done, step.State));
        var end = steps[done];
        Assert.Equal((endLabel, TimelineState.Ended, (DateTime?)ended, failed), (end.Label, end.State, end.Time, end.Failed));
        Assert.All(steps.Skip(done + 1), step => Assert.Equal((TimelineState.NotReached, DeliveryTimeline.NotReachedNote, (DateTime?)null), (step.State, step.Note, step.Time)));
        Assert.DoesNotContain(steps, step => step.State is TimelineState.Current or TimelineState.Pending);
        Assert.Equal(7, steps.Count);
    }

    [Fact]
    public void Cizelge_AtanmisTahsisinSuresiDoldu_TeslimAlmaGerceklesmediDegilKaydedilmediDiyeGosterilir()
    {
        // R-11: gıda fiziksel olarak alınmış ama "Teslim aldım" kaydı yapılmamış olabilir; çizelge yalnızca kaydın yokluğunu bildirir.
        var steps = DeliveryTimeline.For(Row(AllocationStatus.Expired, 3, T0.AddHours(30)));
        var pickUp = steps.Single(step => step.Label == DeliveryTimeline.PickedUpStep);

        Assert.Equal((TimelineState.NotReached, "Kaydedilmedi"), (pickUp.State, pickUp.Note));
        Assert.DoesNotContain(steps, step => step.Note is not null && step.Note.Contains("Gerçekleşmedi", StringComparison.Ordinal));
    }

    [Fact]
    public void DurumTonlari_RenkMetindenDegilDurumdanGelir_HerGorunenAdGeriCozulur()
    {
        foreach (var status in Enum.GetValues<AllocationStatus>())
        {
            Assert.Equal(StatusTones.Of(status), StatusTones.OfDisplayName(DisplayNames.Of(status)));
        }

        Assert.Equal(StatusTone.Danger, StatusTones.Of(AllocationStatus.DeliveryFailed));
        Assert.Equal(StatusTone.Success, StatusTones.Of(AllocationStatus.Delivered));
        Assert.Equal(StatusTone.Pending, StatusTones.Of(AllocationStatus.Proposed));
        Assert.Equal(StatusTone.Neutral, StatusTones.OfDisplayName("bilinmeyen metin"));
    }

    [Fact]
    public void Tahsisler_Suzgecler_YalnizcaGorunumuDaraltir_AyrintiPanelindeCizelgeVeSiradakiIslem() => Sta.Run(async () =>
    {
        using var app = Demo();
        var delivered = AllocationActionsUiTests.CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, delivered).IsSuccess);
        var module = new AllocationsModule(app.Context(Yonetici));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        Assert.Equal(
            [GridModule<AllocationRow>.AllFilterText, AllocationsModule.PendingFilterText, AllocationsModule.ActiveFilterText,
                AllocationsModule.CompletedFilterText, AllocationsModule.ProblemFilterText, AllocationsModule.ClosedFilterText],
            module.FilterNames);
        Assert.Equal(GridModule<AllocationRow>.AllFilterText, module.ActiveFilter);
        Assert.Equal(1, module.View.RowCount);

        Assert.True(module.ApplyFilter(AllocationsModule.CompletedFilterText));
        Assert.Equal(0, module.View.RowCount);
        Assert.Null(module.Detail!.Detail);
        Assert.True(module.ApplyFilter(AllocationsModule.ActiveFilterText));
        Assert.Equal(1, module.View.RowCount);
        Assert.Single(module.Rows);

        Assert.True(module.Select(delivered));
        var detail = module.Detail.Detail!;
        Assert.Equal($"Tahsis {delivered}", detail.Title);
        Assert.Equal(DisplayNames.Of(AllocationStatus.Accepted), detail.StatusText);
        Assert.Equal([TimelineState.Done, TimelineState.Done, TimelineState.Current], detail.Timeline!.Take(3).Select(step => step.State));
        Assert.Contains("gönüllü", detail.NextStep, StringComparison.OrdinalIgnoreCase);
        Assert.False(module.ApplyFilter("Olmayan süzgeç"));
    });

    [Fact]
    public void AcikGorevAyrintisi_AdresIcermez() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        var module = new OpenTasksModule(app.Context(Gonullu));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        Assert.True(module.Select(allocationId));
        var detail = module.Detail!.Detail!;
        Assert.DoesNotContain(detail.Fields, field => field.Label.Contains("adres", StringComparison.OrdinalIgnoreCase));
        Assert.Null(detail.Timeline);
        Assert.Contains("Teslim aldım", detail.NextStep, StringComparison.Ordinal);
    });

    [Fact]
    public void GenelBakis_YoneticiDikkatListesi_IlgiliEkraniSuzgecleAcar_DigerRollerdeListeYok() => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        using var main = Sta.ShowOffscreen(new MainForm(app.Context(Yonetici)));
        await main.ShowModuleAsync(OverviewModule.MenuText);
        var overview = Assert.IsType<OverviewModule>(main.ActiveModule);
        await overview.RefreshDataAsync();

        var pending = Assert.Single(overview.AttentionItems, item => item.Filter == AllocationsModule.PendingFilterText);
        Assert.Equal(1, pending.Count);
        Assert.All(overview.AttentionItems, item => Assert.True(item.Count > 0));

        await main.ShowModuleAsync(pending.Target, pending.Filter);
        var allocations = Assert.IsType<AllocationsModule>(main.ActiveModule);
        Assert.Equal(AllocationsModule.PendingFilterText, allocations.ActiveFilter);
        Assert.Equal(1, allocations.View.RowCount);

        var donorOverview = new OverviewModule(app.Context(Firin), _ => Task.CompletedTask);
        using var host = Sta.Host(donorOverview);
        await donorOverview.RefreshDataAsync();
        Assert.Empty(donorOverview.AttentionItems);
    });

    [Fact]
    public void Eslestirme_OneriAyrintisi_SiralamaVeUygunlukAciklanir_MesafeKilometreDegildir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = app.Time.GetUtcNow().UtcDateTime;
        Assert.True(app.Services.Donations.CreateDonation(app.Login(Firin).UserId,
            [new(FoodCategory.BakeryGoods, "Ekmek", 10, Unit.Adet, now.AddDays(3), now.AddDays(2), StorageCondition.Ambient, true, null)]).IsSuccess);
        Assert.True(app.Services.NeedRequests.CreateNeedRequest(app.Login(Asevi).UserId,
            new(FoodCategory.BakeryGoods, "Ekmek", 25, Unit.Adet, Priority.High, now.AddDays(1), StorageCondition.Ambient)).IsSuccess);
        var module = new MatchingModule(app.Context(Yonetici));
        using var host = Sta.Host(module);

        await module.RunMatchingAsync();

        var proposal = Assert.Single(module.Rows);
        Assert.True(module.Select(proposal.AllocationId));
        var detail = module.Detail!.Detail!;
        Assert.Equal(MatchingModule.RankingExplanation + " " + MatchingModule.EligibilityExplanation, detail.Explanation);
        Assert.Contains(detail.Fields, field => field.Label == "Önerilen miktar" && field.Value == "10 Adet");
        Assert.Contains(detail.Fields, field => field.Label == "X/Y mesafe" && field.Value.Contains("kilometre veya süre değildir", StringComparison.Ordinal));
        Assert.Contains("küçük olanıdır", detail.Explanation, StringComparison.Ordinal);
    });

    [Fact]
    public void BagisVeTalepAyrintisi_HesaplananDegerleriGosterir_SuzgecDurumaGoreDaraltir() => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var donations = new DonationsModule(app.Context(Yonetici));
        var needs = new NeedRequestsModule(app.Context(Asevi));
        using var donationHost = Sta.Host(donations);
        using var needHost = Sta.Host(needs);
        await donations.RefreshDataAsync();
        await needs.RefreshDataAsync();

        var donation = Assert.Single(donations.Rows);
        Assert.True(donations.Select(donation.Id));
        Assert.Equal(DisplayNames.Of(Business.Accounting.DonationDisplayStatus.InProgress), donations.Detail!.Detail!.StatusText);
        Assert.Contains(donations.Detail.Detail.Fields, field => field.Value.Contains("rezerve 10", StringComparison.Ordinal));
        Assert.True(donations.ApplyFilter(DisplayNames.Of(Business.Accounting.DonationDisplayStatus.Completed)));
        Assert.Equal(0, donations.View.RowCount);

        var need = Assert.Single(needs.Rows);
        Assert.True(needs.Select(need.Id));
        Assert.Contains(needs.Detail!.Detail!.Fields, field => field.Label.StartsWith("Karşılanmamış", StringComparison.Ordinal) && field.Value.StartsWith("10 · 10 · 0", StringComparison.Ordinal));
        Assert.True(needs.ApplyFilter(NeedRequestsModule.OpenCapacityFilterText));
        Assert.Equal(0, needs.View.RowCount);
    });

    [Fact]
    public void Menu_SeciliOge_KurumsalYesilTonda() => Sta.Run(() =>
    {
        using var app = Demo();
        using var main = Sta.ShowOffscreen(new MainForm(app.Context(Yonetici)));

        Assert.Equal(Theme.BrandLight, main.NavigationMenu.Appearance.Item.Pressed.BackColor);
        Assert.Equal(Theme.BrandDark, main.NavigationMenu.Appearance.Item.Pressed.ForeColor);
        Assert.True(main.NavigationMenu.Appearance.Item.Pressed.Options.UseBackColor);
        return Task.CompletedTask;
    });

    [Fact]
    public void YeniBagis_KayittanOnceOzetGosterilir_VazgecilirseKayitYapilmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs { ConfirmAnswer = false };
        using var form = Sta.ShowOffscreen(new NewDonationForm(app.Context(Firin, dialogs)));
        Editors.Select(form.CategoryEdit, FoodCategory.BakeryGoods);
        form.ProductEdit.Text = "Ekmek";
        form.QuantityEdit.Value = 30;
        Editors.Select(form.UnitEdit, Unit.Adet);
        Editors.Select(form.StorageEdit, StorageCondition.Ambient);
        form.DeadlineEdit.EditValue = DateTime.Now.AddDays(2);
        form.AddItem();

        await form.ConfirmAndSaveAsync();

        var (title, message) = Assert.Single(dialogs.Confirmations);
        Assert.Equal("Bağışı kaydet", title);
        Assert.Contains("1 kalemli bağış", message, StringComparison.Ordinal);
        Assert.Contains("Ekmek (Unlu mamul): 30 Adet", message, StringComparison.Ordinal);
        Assert.Contains("düzenlenemez", message, StringComparison.Ordinal);
        Assert.Null(form.CreatedDonation);
        Assert.Empty(app.Services.Donations.ListDonations(app.Login(Firin).UserId).Value);

        dialogs.ConfirmAnswer = true;
        await form.ConfirmAndSaveAsync();
        Assert.NotNull(form.CreatedDonation);
        Assert.Single(app.Services.Donations.ListDonations(app.Login(Firin).UserId).Value);
    });

    [Fact]
    public void Formlar_ZorunluAlanlarIsaretli_VeAciklamaVar() => Sta.Run(() =>
    {
        using var app = Demo();
        using var donation = Sta.ShowOffscreen(new NewDonationForm(app.Context(Firin)));
        using var need = Sta.ShowOffscreen(new NewNeedRequestForm(app.Context(Asevi)));

        Assert.EndsWith("*</color>", Caption(donation, donation.ProductEdit), StringComparison.Ordinal);
        Assert.EndsWith("*</color>", Caption(need, need.RequiredByEdit), StringComparison.Ordinal);
        Assert.StartsWith("Gerekli tarih", Caption(need, need.RequiredByEdit), StringComparison.Ordinal);
        Assert.Equal("Ambalaj bilgisi (isteğe bağlı)", Caption(donation, donation.PackagingEdit));
        Assert.Contains(AllText(donation), text => text == FormLayout.RequiredNote);
        Assert.Contains(AllText(need), text => text == FormLayout.RequiredNote);
        return Task.CompletedTask;
    });

    private static string Caption(Control form, Control editor) =>
        AllControls(form).OfType<DevExpress.XtraLayout.LayoutControl>()
            .SelectMany(layout => layout.Items.OfType<DevExpress.XtraLayout.LayoutControlItem>())
            .Single(item => item.Control == editor).Text;

    private static IEnumerable<Control> AllControls(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => AllControls(child).Prepend(child));

    private static IEnumerable<string> AllText(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => AllText(child).Prepend(child.Text));
}
