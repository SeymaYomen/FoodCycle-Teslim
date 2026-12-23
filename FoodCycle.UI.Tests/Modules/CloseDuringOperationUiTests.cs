using FoodCycle.UI.Common;
using FoodCycle.UI.Forms;
using FoodCycle.UI.Modules;
using FoodCycle.UI.Tests.Support;
using static FoodCycle.UI.Tests.Support.UiTestApp;

namespace FoodCycle.UI.Tests.Modules;

/// <summary>
/// Arka plan işlemi sürerken pencere kapatılır veya oturum kapatılırsa işlemin dönüşü serbest bırakılmış denetimlere dokunmamalı ve kullanıcıya
/// "beklenmeyen hata" iletisi çıkmamalıdır. Düzeltmeden önce tahsis ekranı <c>NullReferenceException</c> veriyordu.
/// </summary>
[Trait("Katman", "UI")]
public sealed class CloseDuringOperationUiTests
{
    public static TheoryData<string> Modules => ["Bağışlar", "Eşleştirme", "Tahsis ve teslimat", "Raporlar", "Kullanıcılar", "İşlem geçmişi"];

    [Theory]
    [MemberData(nameof(Modules))]
    public void YuklemeSirasindaPencereKapatilirsa_HataVeIletiOlusmaz(string module) => Sta.Run(async () =>
    {
        using var app = Demo();
        AllocationActionsUiTests.CreateProposal(app);
        var dialogs = new RecordingDialogs();
        var screen = Create(module, app.Context(Yonetici, dialogs));
        var host = Sta.Host(screen);

        var operation = screen is MatchingModule matching ? matching.RunMatchingAsync() : screen.RefreshDataAsync();
        host.Close();
        host.Dispose();
        await operation;

        Assert.True(screen.IsDisposed);
        Assert.Empty(dialogs.Errors);
        Assert.Empty(dialogs.Unexpected);
        Assert.Empty(dialogs.Infos);
    });

    [Fact]
    public void IslemGecmisiAcilirkenPencereKapatilirsa_GecmisPenceresiAcilmaz() => Sta.Run(async () =>
    {
        using var app = Demo();
        var allocationId = AllocationActionsUiTests.CreateProposal(app);
        var dialogs = new RecordingDialogs();
        var screen = new AllocationsModule(app.Context(Yonetici, dialogs));
        var host = Sta.Host(screen);
        await screen.RefreshDataAsync();
        Assert.True(screen.Select(allocationId));

        var operation = screen.ShowHistoryAsync(screen.SelectedRow!);
        host.Close();
        host.Dispose();
        await operation;

        Assert.Empty(dialogs.Histories);
        Assert.Empty(dialogs.Errors);
        Assert.Empty(dialogs.Unexpected);
    });

    [Fact]
    public void IlkEkranYuklenirkenCikisYapilirsa_AnaPencereHatasizKapanir() => Sta.Run(async () =>
    {
        using var app = Demo();
        var dialogs = new RecordingDialogs();
        var form = Sta.ShowOffscreen(new MainForm(app.Context(Yonetici, dialogs)));

        var operation = form.ShowModuleAsync("Tahsisler ve teslimatlar");
        form.Logout();
        form.Dispose();
        await operation;

        Assert.True(form.LogoutRequested);
        Assert.Empty(dialogs.Errors);
        Assert.Empty(dialogs.Unexpected);
    });

    private static ModuleBase Create(string module, UiContext context) => module switch
    {
        "Bağışlar" => new DonationsModule(context),
        "Eşleştirme" => new MatchingModule(context),
        "Tahsis ve teslimat" => new AllocationsModule(context),
        "Raporlar" => new ReportsModule(context),
        "Kullanıcılar" => new UsersModule(context),
        "İşlem geçmişi" => new AuditModule(context),
        _ => throw new ArgumentOutOfRangeException(nameof(module), module, null)
    };
}
