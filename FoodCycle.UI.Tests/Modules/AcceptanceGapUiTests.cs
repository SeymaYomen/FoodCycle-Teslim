using System.Text.RegularExpressions;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.NeedManagement;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.UI.Common;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Rows;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Modules;

/// <summary>
/// F3-10 kabul matrisinde kısmen karşılanan maddelerin ekran tarafı (gerçek DevExpress denetimleri, gerçek SQLite):
/// FR-07 ve AT-25 (bağış ve talep listelerinde tahsis işaretleri), FR-14 ve AT-27 (eşleştirme gerekçesi), NFR-10 (mesafe dili).
/// Ekranlar yalnızca Business sonuçlarını biçimlendirir; kararlar Business'tadır.
/// </summary>
[Trait("Katman", "UI")]
public sealed class AcceptanceGapUiTests
{
    private static readonly Regex Kilometre = new(@"\bkm\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void GonulluGorevEkrani_R11UyarisiniVeTeslimAlmaOnayiniGosterir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        var dialogs = new RecordingDialogs { ConfirmAnswer = false };
        var tasks = new AllocationsModule(app.Context(Gonullu, dialogs));
        using (Sta.Host(tasks))
        {
            await tasks.RefreshDataAsync();
            var note = Assert.Single(tasks.Controls.OfType<FoodCycle.UI.Forms.Callout>(), callout => callout.Text.Contains("R-11", StringComparison.Ordinal));
            Assert.Contains("\"Teslim aldım\"", note.Text, StringComparison.Ordinal);
            Assert.Contains("yazılım fiziksel teslim almayı doğrulayamaz", note.Text, StringComparison.Ordinal);
        }

        var admin = new AllocationsModule(app.Context(Yonetici));
        using (Sta.Host(admin))
        {
            await admin.RefreshDataAsync();
            Assert.DoesNotContain(admin.Controls.OfType<FoodCycle.UI.Forms.Callout>(), callout => callout.Text.Contains("R-11", StringComparison.Ordinal));
        }

        // Teslim alma onay sorusu reddedilirse kayıt yapılmaz.
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ClaimTask(app.Login(Gonullu).UserId, allocationId).IsSuccess);
        using (Sta.Host(tasks = new AllocationsModule(app.Context(Gonullu, dialogs))))
        {
            await tasks.RefreshDataAsync();
            Assert.True(tasks.Select(allocationId));
            await tasks.PickUpAsync(tasks.SelectedRow!);
            Assert.Contains(dialogs.Confirmations, c => c.Message.Contains("fiziksel olarak teslim aldınız mı", StringComparison.Ordinal));
            Assert.Equal(AllocationStatus.Assigned, tasks.SelectedRow!.Status);
        }
    });

    [Fact]
    public void BagisVeTalepListeleri_SuresiDolmusTahsisiIsaretler_DurumuDegistirmez_FR07_AT25() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        app.Time.Advance(TimeSpan.FromHours(25));
        var eventsBefore = app.Services.AuditLog.ListEvents(app.Login(Yonetici).UserId).Value.Count;

        var donations = new DonationsModule(app.Context(Firin));
        using (Sta.Host(donations))
        {
            await donations.RefreshDataAsync();
            var item = Assert.Single(donations.VisibleItems);
            Assert.Equal($"#{allocationId} Önerildi 10 (süresi doldu, işlenmedi)", item.Allocations);
        }

        var needs = new NeedRequestsModule(app.Context(Asevi));
        using (Sta.Host(needs))
        {
            await needs.RefreshDataAsync();
            Assert.Contains("(süresi doldu, işlenmedi)", Assert.Single(needs.Rows).Allocations, StringComparison.Ordinal);
        }

        var allocation = Assert.Single(app.Services.AllocationQueries.ListAllocations(app.Login(Yonetici).UserId).Value);
        Assert.Equal(AllocationStatus.Proposed, allocation.Status);
        Assert.Equal(eventsBefore, app.Services.AuditLog.ListEvents(app.Login(Yonetici).UserId).Value.Count);
    });

    [Fact]
    public void BagisListesi_TeslimattakiVeSorunKayitliTahsisiIsaretler_FR07() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ClaimTask(app.Login(Gonullu).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ReportPickedUp(app.Login(Gonullu).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Allocations
            .ReportDeliveryProblem(app.Login(Yonetici).UserId, allocationId, "Araç arızalandı, teslim gecikecek.").IsSuccess);

        var donations = new DonationsModule(app.Context(Firin));
        using var host = Sta.Host(donations);
        await donations.RefreshDataAsync();

        var text = Assert.Single(donations.VisibleItems).Allocations;
        Assert.Contains("teslimatta, onay bekleniyor", text, StringComparison.Ordinal);
        Assert.Contains("sorun kaydı var", text, StringComparison.Ordinal);
        Assert.DoesNotContain("arızalandı", text, StringComparison.Ordinal);
    });

    [Fact]
    public void Eslestirme_GerekceOncelikMesafeVeTalepZamaniniGosterir_SiralamaDegerleriyleAynidir_FR14_AT27() => Sta.Run(async () =>
    {
        using var app = Demo();
        var now = app.Time.GetUtcNow().UtcDateTime;
        Assert.True(app.Services.Donations.CreateDonation(
            app.Login(Firin).UserId,
            [new DonationItemInput(FoodCategory.BakeryGoods, "Ekmek", 30, Unit.Adet, now.AddDays(3), now.AddDays(2), StorageCondition.Ambient, true, null)])
            .IsSuccess);
        Assert.True(app.Services.NeedRequests.CreateNeedRequest(app.Login(Asevi).UserId, Need(20, Priority.High, now)).IsSuccess);
        app.Time.Advance(TimeSpan.FromHours(1));
        Assert.True(app.Services.NeedRequests.CreateNeedRequest(app.Login(Ogrenci).UserId, Need(15, Priority.Medium, now)).IsSuccess);
        var needs = app.Services.NeedRequests.ListNeedRequests(app.Login(Yonetici).UserId).Value.ToDictionary(need => need.Id);

        var matching = new MatchingModule(app.Context(Yonetici));
        using var host = Sta.Host(matching);
        await matching.RunMatchingAsync();
        var eventsAfterMatching = app.Services.AuditLog.ListEvents(app.Login(Yonetici).UserId).Value.Count;
        await matching.RefreshDataAsync();

        Assert.Equal(2, matching.Rows.Count);
        Assert.Equal([DisplayNames.Of(Priority.High), DisplayNames.Of(Priority.Medium)], matching.Rows.Select(row => row.Priority));
        foreach (var row in matching.Rows)
        {
            var need = needs[row.NeedRequestId];
            Assert.Equal(TimeDisplay.ToLocal(need.CreatedAt), row.NeedCreatedAt);
            Assert.Equal(MatchingModule.ReasonText(need.Priority, row.Distance, need.CreatedAt), row.Reason);
            Assert.Contains(row.Priority, row.Reason, StringComparison.Ordinal);
            Assert.Contains(row.NeedCreatedAt.ToString(TimeDisplay.DateTimeFormat), row.Reason, StringComparison.Ordinal);
            Assert.DoesNotMatch(Kilometre, row.Reason);
        }

        Assert.True(matching.Rows[0].NeedCreatedAt < matching.Rows[1].NeedCreatedAt);
        Assert.Equal(eventsAfterMatching, app.Services.AuditLog.ListEvents(app.Login(Yonetici).UserId).Value.Count);
    });

    [Fact]
    public void ButunEkranlar_MesafeyiKilometreOlarakGostermez_NFR10() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        var texts = new List<string>();

        foreach (var (email, modules) in new (string, Func<UiContext, ModuleBase>[])[]
        {
            (Yonetici, [c => new UsersModule(c), c => new MatchingModule(c), c => new AllocationsModule(c), c => new DonationsModule(c),
                c => new NeedRequestsModule(c), c => new AuditModule(c), c => new ReportsModule(c)]),
            (Gonullu, [c => new OpenTasksModule(c), c => new AllocationsModule(c), c => new ReportsModule(c)]),
            (Asevi, [c => new NeedRequestsModule(c), c => new AllocationsModule(c)]),
            (Firin, [c => new DonationsModule(c), c => new AllocationsModule(c)])
        })
        {
            foreach (var create in modules)
            {
                var module = create(app.Context(email));
                using var host = Sta.Host(module);
                if (module is MatchingModule matching)
                {
                    await matching.RunMatchingAsync();
                }

                await module.RefreshDataAsync();
                Collect(module, texts);
            }
        }

        Assert.Contains(texts, text => text.Contains("X/Y", StringComparison.Ordinal));
        Assert.DoesNotContain(texts, text => Kilometre.IsMatch(text));
    });

    private static NeedRequestInput Need(decimal quantity, Priority priority, DateTime now) =>
        new(FoodCategory.BakeryGoods, "Ekmek", quantity, Unit.Adet, priority, now.AddDays(1), StorageCondition.Ambient);

    /// <summary>Ekranda görünen bütün metinler: denetim metinleri, tablo sütun başlıkları ve hücre metinleri.</summary>
    private static void Collect(Control control, List<string> texts)
    {
        if (!string.IsNullOrWhiteSpace(control.Text))
        {
            texts.Add(control.Text);
        }

        if (control is GridControl { MainView: GridView view })
        {
            foreach (DevExpress.XtraGrid.Columns.GridColumn column in view.Columns)
            {
                texts.Add(column.GetCaption());
                for (var row = 0; row < view.RowCount; row++)
                {
                    texts.Add(view.GetRowCellDisplayText(row, column) ?? "");
                }
            }
        }

        foreach (Control child in control.Controls)
        {
            Collect(child, texts);
        }
    }
}
