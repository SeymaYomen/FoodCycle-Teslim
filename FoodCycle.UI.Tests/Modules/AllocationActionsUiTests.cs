using FoodCycle.Business.Common;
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
/// Tahsis ekranındaki işlemler: onay iletişim kutusu, iptal ve başarısız teslim girdileri, işlem geçmişi ve yetkinin Business'ta yeniden
/// denetlenmesi (menüde görünmeyen işlem başka bir aktör bağlamıyla çağrıldığında da reddedilir).
/// </summary>
[Trait("Katman", "UI")]
public sealed class AllocationActionsUiTests
{
    [Fact]
    public void Ret_OnayVerilmezseDegisiklikYok_OnaylanincaReddedilir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = CreateProposal(app);
        var dialogs = new RecordingDialogs { ConfirmAnswer = false };
        var module = new AllocationsModule(app.Context(Asevi, dialogs));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        Assert.True(module.Select(allocationId));
        Assert.True(module.FindAction(AllocationsModule.RejectText)!.Enabled);
        Assert.Null(module.FindAction(AllocationsModule.PickUpText));
        Assert.Null(module.FindAction(AllocationsModule.CancelText));

        await module.RejectAsync(module.SelectedRow!);
        Assert.Equal(AllocationStatus.Proposed, Assert.Single(module.Rows).Status);

        dialogs.ConfirmAnswer = true;
        await module.RejectAsync(module.SelectedRow!);
        Assert.Equal(AllocationStatus.Rejected, Assert.Single(module.Rows).Status);
        Assert.Equal(2, dialogs.Confirmations.Count);
        Assert.Empty(dialogs.Errors);
        Assert.Contains("reddedildi", module.StatusLabel.Text, StringComparison.Ordinal);
    });

    [Fact]
    public void BaskaGonullu_GorevTeslimAlamaz_HataBusinesstanGelir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ClaimTask(app.Login(Gonullu).UserId, allocationId).IsSuccess);
        const string ikinci = "ikinci.gonullu@foodcycle.example";
        app.AddVolunteer(100, ikinci);

        var owner = new AllocationsModule(app.Context(Gonullu));
        using (Sta.Host(owner))
        {
            await owner.RefreshDataAsync();
            owner.Select(allocationId);
            Assert.True(owner.FindAction(AllocationsModule.PickUpText)!.Enabled);
        }

        var dialogs = new RecordingDialogs();
        var other = new AllocationsModule(app.Context(ikinci, dialogs));
        using (Sta.Host(other))
        {
            await other.RefreshDataAsync();
            Assert.Empty(other.Rows);

            await other.PickUpAsync(owner.Rows.Single(row => row.Id == allocationId));

            var error = Assert.Single(dialogs.Errors);
            Assert.Contains(error.Code, new[] { BusinessErrorCode.NotOwner, BusinessErrorCode.PermissionDenied });
            Assert.StartsWith(ErrorTexts.Title(error.Code), other.StatusLabel.Text, StringComparison.Ordinal);
        }

        var status = app.Services.AllocationQueries.ListAllocations(app.Login(Yonetici).UserId).Value.Single(a => a.Id == allocationId).Status;
        Assert.Equal(AllocationStatus.Assigned, status);
    });

    [Fact]
    public void Yonetici_IptalGerekcesiVerilmezseIptalEtmez_VerilinceIptalEder() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = CreateProposal(app);
        var dialogs = new RecordingDialogs { TextAnswer = null };
        var module = new AllocationsModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        module.Select(allocationId);
        Assert.Null(module.FindAction(AllocationsModule.AcceptText));

        await module.CancelAsync(module.SelectedRow!);
        Assert.Equal(AllocationStatus.Proposed, module.SelectedRow!.Status);

        dialogs.TextAnswer = "Bağışçı ürünü geri çekti.";
        await module.CancelAsync(module.SelectedRow!);
        module.Select(allocationId);
        Assert.Equal(AllocationStatus.Cancelled, module.SelectedRow!.Status);
        Assert.Empty(dialogs.Errors);
    });

    [Fact]
    public void Yonetici_SorunKaydiDurumuDegistirmez_BasarisizTeslimKapatilir_GecmisGosterilir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = CreateProposal(app);
        var volunteerId = app.Login(Gonullu).UserId;
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ClaimTask(volunteerId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ReportPickedUp(volunteerId, allocationId).IsSuccess);

        var dialogs = new RecordingDialogs { TextAnswer = "Araç arızalandı." };
        var module = new AllocationsModule(app.Context(Yonetici, dialogs));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();
        module.Select(allocationId);
        Assert.True(module.FindAction(AllocationsModule.CloseFailedText)!.Enabled);
        Assert.False(module.FindAction(AllocationsModule.CancelText)!.Enabled);

        await module.ReportProblemAsync(module.SelectedRow!);
        module.Select(allocationId);
        Assert.Equal(AllocationStatus.PickedUp, module.SelectedRow!.Status);

        dialogs.CloseFailedAnswer = new CloseFailedDeliveryInput("Gıda bozuldu, teslim edilemedi.", false, "Gönüllü telefonu");
        await module.CloseFailedAsync(module.SelectedRow!);
        module.Select(allocationId);
        Assert.Equal(AllocationStatus.DeliveryFailed, module.SelectedRow!.Status);
        Assert.Empty(dialogs.Errors);

        await module.ShowHistoryAsync(module.SelectedRow!);
        var (_, rows) = Assert.Single(dialogs.Histories);
        Assert.True(rows.Count >= 5, $"Beklenen en az 5 olay, bulunan {rows.Count}.");

        var donor = new DonationsModule(app.Context(Firin));
        using (Sta.Host(donor))
        {
            await donor.RefreshDataAsync();
            var item = Assert.Single(Assert.Single(donor.Rows).Items);
            Assert.Equal(0m, item.Available);
            Assert.Equal(0m, item.Delivered);
        }
    });

    [Theory]
    [InlineData(Yonetici, true, true)]
    [InlineData(Gonullu, true, true)]
    [InlineData(Asevi, false, true)]
    [InlineData(Firin, true, false)]
    public void KurumAdresleri_RoleGoreYalnizcaYetkiliAdreslerGosterilir(string email, bool pickup, bool dropOff) => Sta.Run(async () =>
    {
        // DD-49: Admin ve atanmış gönüllü iki adresi, bağışçı yalnızca kendi alış adresini, alıcı yalnızca kendi teslim adresini görür.
        using var app = Demo();
        var allocationId = CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);
        Assert.True(app.Services.Deliveries.ClaimTask(app.Login(Gonullu).UserId, allocationId).IsSuccess);

        var module = new AllocationsModule(app.Context(email));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        var row = Assert.Single(module.Rows);
        Assert.Equal(pickup, module.IsColumnVisible(nameof(AllocationRow.PickupAddress)));
        Assert.Equal(dropOff, module.IsColumnVisible(nameof(AllocationRow.DropOffAddress)));
        Assert.Equal(pickup, !string.IsNullOrEmpty(row.PickupAddress));
        Assert.Equal(dropOff, !string.IsNullOrEmpty(row.DropOffAddress));
    });

    [Fact]
    public void AcikGorevler_UstlenilmedenAdresGostermez() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = CreateProposal(app);
        Assert.True(app.Services.Allocations.AcceptProposal(app.Login(Asevi).UserId, allocationId).IsSuccess);

        var module = new OpenTasksModule(app.Context(Gonullu));
        using var host = Sta.Host(module);
        await module.RefreshDataAsync();

        var row = Assert.Single(module.Rows);
        Assert.Null(row.PickupAddress);
        Assert.Null(row.DropOffAddress);
        Assert.False(module.IsColumnVisible(nameof(AllocationRow.PickupAddress)));
        Assert.False(module.IsColumnVisible(nameof(AllocationRow.DropOffAddress)));
    });

    /// <summary>Servislerle 10 adet ekmek bağışı ve Aşevi'nin 10 adetlik talebini oluşturur, eşleştirmeyi çalıştırır; öneri kimliğini döndürür.</summary>
    internal static int CreateProposal(UiTestApp app)
    {
        var now = app.Time.GetUtcNow().UtcDateTime;
        var donation = app.Services.Donations.CreateDonation(
            app.Login(Firin).UserId,
            [new DonationItemInput(FoodCategory.BakeryGoods, "Ekmek", 10, Unit.Adet, now.AddDays(3), now.AddDays(2), StorageCondition.Ambient, true, null)]);
        Assert.True(donation.IsSuccess, donation.Error?.Message);
        var need = app.Services.NeedRequests.CreateNeedRequest(
            app.Login(Asevi).UserId,
            new NeedRequestInput(FoodCategory.BakeryGoods, "Ekmek", 10, Unit.Adet, Priority.High, now.AddDays(1), StorageCondition.Ambient));
        Assert.True(need.IsSuccess, need.Error?.Message);
        var matching = app.Services.Matching.RunMatching(app.Login(Yonetici).UserId);
        Assert.True(matching.IsSuccess, matching.Error?.Message);
        return Assert.Single(matching.Value.Proposals).AllocationId;
    }
}
