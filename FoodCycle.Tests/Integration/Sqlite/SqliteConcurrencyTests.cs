using System.Diagnostics;
using FoodCycle.Business.Auditing;
using FoodCycle.Business.Common;
using FoodCycle.Business.DonationManagement;
using FoodCycle.Business.Fulfillment;
using FoodCycle.Business.Matching;
using FoodCycle.Business.Reservations;
using FoodCycle.Business.UserManagement;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Sqlite;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Food;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;
using static FoodCycle.Tests.Integration.Sqlite.SqliteScenario;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// Faz 4 (DD-26, DD-41, DD-46, NFR-13): aynı veri tabanı dosyasına bağlı <b>ayrı bağlantılar ve iş parçacıklarıyla</b> gerçek SQLite yazma kilidi,
/// durum koşullu güncelleme ve yarış durumları (AT-32, AT-42 (c)). Yarış testleri birden çok kez tekrarlanır; her sıralamada değişmezler
/// sınanır (zamanlama belirlenimci değildir, değişmezler her sonuçta geçerli olmalıdır).
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqliteConcurrencyTests : IDisposable
{
    private readonly SqliteTestDatabase _db = new(busyTimeout: TimeSpan.FromSeconds(10));

    public SqliteConcurrencyTests()
    {
        KullanicilariEkle(_db.Store);
        At01Verisi(_db.Store);
    }

    public void Dispose() => _db.Dispose();

    // ---------- AT-32: iki eşleştirme aynı anda ----------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void AT32_IkiBaglantidanEsZamanliEslestirme_AyniStokIkiKezAyrilmaz_ToplamOtuzuAsmaz(int tekrar)
    {
        Assert.True(tekrar > 0);
        var birinci = Eslestirme(_db.Reopen());
        var ikinci = Eslestirme(_db.Reopen());

        var (a, b) = AyniAnda(() => birinci.RunMatching(YoneticiId), () => ikinci.RunMatching(YoneticiId));

        Assert.True(a.IsSuccess && b.IsSuccess);
        var oneriler = a.Value.Proposals.Concat(b.Value.Proposals).ToList();
        Assert.Equal([10m, 20m], oneriler.Select(o => o.Quantity).Order());
        Assert.True(a.Value.Proposals.Count == 0 || b.Value.Proposals.Count == 0); // ikinci çalıştırma kilit altında güncel veriyi görür
        Assert.Equal(30m, ToplamTahsis());
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"));
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Action = 'Propose';"));
    }

    /// <summary>
    /// AT-32 (e): iki yürütme sırası belirlenimci olarak zorlanır. Öndeki çalıştırma yazma kilidini alır ve kapıda bekletilir; arkadaki,
    /// öndeki kilit altındayken başlar ve yazma kilidini alamadan bekler. Eşleştirme stok ve kapasiteyi yazma kilidi altında okuduğu için
    /// (WAL'da kilitsiz okuma yalnızca ön denetimdir) kapı açılınca öndeki iki öneriyi yazar, arkadaki güncel veriyi görür ve öneri
    /// üretmez. Sıra her iki bağlantı yönünde de denenir; toplamlar aynıdır.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AT32_BelirlenimciSira_KilitAltindakiCalistirmaBekler_IkiYondeDeToplamlarAyni(bool birinciOnde)
    {
        var birinciDepo = _db.Reopen();
        var ikinciDepo = _db.Reopen();
        var onde = new KapiliFabrika(birinciOnde ? birinciDepo : ikinciDepo, kapiAcik: false);
        var arkada = new KapiliFabrika(birinciOnde ? ikinciDepo : birinciDepo, kapiAcik: true);
        var ondeki = new MatchingService(onde, Saat(Simdi), new ExpirationService(onde.Ic));
        var arkadaki = new MatchingService(arkada, Saat(Simdi), new ExpirationService(arkada));

        var ondekiIs = Task.Run(() => ondeki.RunMatching(YoneticiId));
        Assert.True(onde.KilitAlindi.Wait(TimeSpan.FromSeconds(10)));
        var arkadakiIs = Task.Run(() => arkadaki.RunMatching(YoneticiId));
        Assert.True(arkada.Girdi.Wait(TimeSpan.FromSeconds(10)));
        await Task.Delay(300);
        Assert.False(arkada.KilitAlindi.IsSet);   // öndeki kilidi tutarken arkadaki yazma kilidini alamaz; stok yazma kilidi altında okunur

        onde.Kapi.Set();
        var sonuclar = await Task.WhenAll(ondekiIs, arkadakiIs).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal([20m, 10m], sonuclar[0].Value.Proposals.Select(o => o.Quantity));
        Assert.Empty(sonuclar[1].Value.Proposals);
        Assert.Equal(30m, ToplamTahsis());
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"));
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Action = 'Propose';"));
        using var okuma = _db.Store.Begin(UnitOfWorkMode.Read);
        Assert.Equal((20m, 10m), (okuma.Allocations.GetByNeedRequest(1).Sum(a => a.Quantity), okuma.Allocations.GetByNeedRequest(2).Sum(a => a.Quantity)));
    }

    [Fact]
    public void AT32_IkinciEslestirmeKilitAlinamazsa_StoreBusy_HicbirKayitYazmaz_SonraTekrarDenemeTutarlidir()
    {
        var kisaBekleme = _db.Reopen(TimeSpan.FromMilliseconds(200));
        var eslestirme = Eslestirme(kisaBekleme);

        using (_db.Store.Begin(UnitOfWorkMode.Write))
        {
            var sonuc = eslestirme.RunMatching(YoneticiId);
            Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
        }

        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations;"));
        Assert.Equal(0L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents;"));

        var tekrar = eslestirme.RunMatching(YoneticiId);
        Assert.Equal([20m, 10m], tekrar.Value.Proposals.Select(o => o.Quantity));
        Assert.Empty(eslestirme.RunMatching(YoneticiId).Value.Proposals);
        Assert.Equal(30m, ToplamTahsis());
    }

    // ---------- AT-42 (c): süre aşımı ile kabul yarışı ----------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void AT42c_SureAsimiIleKabulYarisi_TekGecerliSonuc_CiftGecisVeTutarsizKayitYok(int tekrar)
    {
        Assert.True(tekrar > 0);
        var vade = Simdi;
        var id = Tahsis(_db.Store, AllocationStatus.Proposed, 20m, vade);
        var sure = new ExpirationService(_db.Reopen());
        var kabul = new AllocationService(_db.Reopen(), Saat(vade.AddTicks(-1)), new ExpirationService(_db.Reopen()));

        var (sureSonucu, kabulSonucu) = AyniAnda(
            () => sure.ExpireOverdueAllocations(YoneticiId, vade),
            () => kabul.AcceptProposal(AsevId, id));

        Assert.True(sureSonucu.IsSuccess);
        var olaylar = Olaylar(id);
        var teslimatVar = _db.Scalar<long>($"SELECT COUNT(*) FROM Deliveries WHERE AllocationId = {id};") == 1;
        Assert.Equal("Expired", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
        Assert.Single(olaylar, AuditActions.Expire);

        if (kabulSonucu.IsSuccess)
        {
            // Kabul önce commit edildi; süre aşımı ardından Accepted tahsisi işledi.
            Assert.Equal([AuditActions.Accept, AuditActions.Expire], olaylar);
            Assert.True(teslimatVar);
        }
        else
        {
            // Süre aşımı önce commit edildi; kabul güncel durumu gördü ve reddedildi, Expired kaldı.
            Assert.Equal(BusinessErrorCode.Expired, kabulSonucu.Error!.Code);
            Assert.Equal([AuditActions.Expire], olaylar);
            Assert.False(teslimatVar);
        }
    }

    // ---------- Süre aşımı ile teslim alma yarışı (R-11) ----------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void SureAsimiIleTeslimAlmaYarisi_YaPickedUpYaExpired_IkisiBirdenOlmaz(int tekrar)
    {
        Assert.True(tekrar > 0);
        var vade = Simdi;
        var id = Tahsis(_db.Store, AllocationStatus.Assigned, 20m, vade);
        var sure = new ExpirationService(_db.Reopen());
        var teslimat = new DeliveryService(_db.Reopen(), Saat(vade.AddTicks(-1)), new ExpirationService(_db.Reopen()));

        var (sureSonucu, teslimSonucu) = AyniAnda(
            () => sure.ExpireOverdueAllocations(YoneticiId, vade),
            () => teslimat.ReportPickedUp(GonulluId, id));

        Assert.True(sureSonucu.IsSuccess);
        var durum = _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};");
        var teslimAlindi = _db.Scalar<long>($"SELECT COUNT(*) FROM Deliveries WHERE AllocationId = {id} AND PickedUpAt IS NOT NULL;") == 1;

        if (teslimSonucu.IsSuccess)
        {
            Assert.Equal("PickedUp", durum);                     // PickedUp sonrası süre aşımı yok (DD-40)
            Assert.True(teslimAlindi);
            Assert.Equal([AuditActions.PickUp], Olaylar(id));
        }
        else
        {
            Assert.Equal(BusinessErrorCode.Expired, teslimSonucu.Error!.Code);
            Assert.Equal("Expired", durum);
            Assert.False(teslimAlindi);
            Assert.Equal([AuditActions.Expire], Olaylar(id));
        }
    }

    // ---------- TryUpdate: başka bağlantının değiştirdiği kayıt ----------

    [Fact]
    public void TryUpdate_BaskaBaglantiDurumuDegistirdiyse_FalseDondururHicbirSeyYazmaz_IsKatmaniConflictVerir()
    {
        var id = Tahsis(_db.Store, AllocationStatus.Proposed, 20m, Simdi.AddDays(1));
        Allocation eskiKopya;
        using (var okuma = _db.Store.Begin(UnitOfWorkMode.Read))
        {
            eskiKopya = okuma.Allocations.GetById(id)!;
        }

        using (var baska = _db.Reopen().Begin(UnitOfWorkMode.Write))
        {
            var guncel = baska.Allocations.GetById(id)!;
            guncel.Reject();
            Assert.True(baska.Allocations.TryUpdate(guncel, AllocationStatus.Proposed));
            baska.Commit();
        }

        using (var yazma = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            eskiKopya.Accept();
            Assert.False(yazma.Allocations.TryUpdate(eskiKopya, AllocationStatus.Proposed));
            yazma.Commit();
        }

        Assert.Equal("Rejected", _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
    }

    // ---------- Eşzamanlı kullanıcı pasifleştirme ----------

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void IkiYoneticiBirbiriniAyniAndaPasiflestirir_YalnizcaBiriBasarili_EnAzBirAktifYoneticiKalir(int tekrar)
    {
        Assert.True(tekrar > 0);
        var birinci = new UserManagementService(_db.Reopen(), Saat(Simdi));
        var ikinci = new UserManagementService(_db.Reopen(), Saat(Simdi));

        var (a, b) = AyniAnda(() => birinci.Deactivate(YoneticiId, IkinciYoneticiId), () => ikinci.Deactivate(IkinciYoneticiId, YoneticiId));

        Assert.True(a.IsSuccess ^ b.IsSuccess);
        Assert.Equal(BusinessErrorCode.InactiveUser, (a.IsSuccess ? b : a).Error!.Code);
        Assert.Equal(1L, _db.Scalar<long>($"SELECT COUNT(*) FROM Users WHERE Role = 'Admin' AND IsActive = 1;"));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Action = 'Deactivate';"));
    }

    [Fact]
    public void AyniKullaniciAyniAndaIkiKezPasiflestirilir_BiriBasarili_DigeriInvalidState_TekOlay()
    {
        var birinci = new UserManagementService(_db.Reopen(), Saat(Simdi));
        var ikinci = new UserManagementService(_db.Reopen(), Saat(Simdi));

        var (a, b) = AyniAnda(() => birinci.Deactivate(YoneticiId, FirinId), () => ikinci.Deactivate(IkinciYoneticiId, FirinId));

        Assert.True(a.IsSuccess ^ b.IsSuccess);
        Assert.Equal(BusinessErrorCode.InvalidState, (a.IsSuccess ? b : a).Error!.Code);
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Action = 'Deactivate';"));
    }

    // ---------- Kilitli veri tabanı ve zaman aşımı ----------

    [Fact]
    public void KilitliVeriTabani_YazmaZamanAsimiSonundaStoreBusy_OkumaEngellenmez_KilitBirakilincaTekrarBasarili()
    {
        var kisa = _db.Reopen(TimeSpan.FromMilliseconds(300));
        var bagis = new DonationService(kisa, Saat(Simdi));
        var girdi = new DonationItemInput(FoodCategory.BakeryGoods, "Simit", 10m, Unit.Adet, Simdi.AddDays(2), null, StorageCondition.Ambient, true, null);

        var kronometre = Stopwatch.StartNew();
        using (var tutan = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            tutan.Donations.Add(new FoodCycle.Entities.Donations.Donation(FirinId, TestData.T0));   // commit edilmeyecek

            var sonuc = bagis.CreateDonation(FirinId, [girdi]);
            kronometre.Stop();

            Assert.Equal(BusinessErrorCode.StoreBusy, sonuc.Error!.Code);
            // 300 ms, 1 saniyeye yuvarlanır; bekleme bu sürede biter (komut zaman aşımının varsayılan 30 saniyesi eklenmez).
            Assert.InRange(kronometre.ElapsedMilliseconds, 900, 5000);

            // WAL: yazma açıkken okuma engellenmez ve commit edilmemiş yazımı görmez.
            var liste = bagis.ListDonations(FirinId);
            Assert.True(liste.IsSuccess);
            Assert.Single(liste.Value);
        }

        var tekrar = bagis.CreateDonation(FirinId, [girdi]);
        Assert.True(tekrar.IsSuccess);
        Assert.Equal(2L, _db.Scalar<long>("SELECT COUNT(*) FROM Donations;"));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM AuditEvents WHERE Action = 'Create';"));
    }

    [Fact]
    public async Task KilitBekleyenYazma_KilitSureIcindeBirakilirsa_Bekler_VeBasarir()
    {
        var bekleyen = _db.Reopen(TimeSpan.FromSeconds(5));
        var tutan = _db.Store.Begin(UnitOfWorkMode.Write);
        var birak = Task.Run(async () =>
        {
            await Task.Delay(300);
            tutan.Dispose();
        });

        var kronometre = Stopwatch.StartNew();
        using (var yazma = bekleyen.Begin(UnitOfWorkMode.Write))
        {
            kronometre.Stop();
            yazma.Commit();
        }

        await birak;
        Assert.True(kronometre.ElapsedMilliseconds >= 200, $"Bekleme beklenenden kısa: {kronometre.ElapsedMilliseconds} ms");
    }

    // ---------- Yardımcılar ----------

    private static MatchingService Eslestirme(SqliteDataStore store) =>
        new(store, Saat(Simdi), new ExpirationService(store));

    /// <summary>
    /// Test düzeneği: yazma iş birimi açılırken <see cref="Girdi"/>, yazma kilidi alındıktan sonra <see cref="KilitAlindi"/> işaretlenir;
    /// kapı kapalıysa iş birimi kapı açılana kadar (kilit tutularak) döndürülmez. Üretim koduna dokunmaz.
    /// </summary>
    private sealed class KapiliFabrika(SqliteDataStore ic, bool kapiAcik) : IUnitOfWorkFactory
    {
        public SqliteDataStore Ic { get; } = ic;

        public ManualResetEventSlim Girdi { get; } = new();

        public ManualResetEventSlim KilitAlindi { get; } = new();

        public ManualResetEventSlim Kapi { get; } = new(kapiAcik);

        public IUnitOfWork Begin(UnitOfWorkMode mode)
        {
            if (mode != UnitOfWorkMode.Write)
            {
                return Ic.Begin(mode);
            }

            Girdi.Set();
            var unitOfWork = Ic.Begin(mode);
            KilitAlindi.Set();
            Kapi.Wait(TimeSpan.FromSeconds(30));
            return unitOfWork;
        }
    }

    private decimal ToplamTahsis()
    {
        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);
        return uow.Allocations.GetByDonationItem(1).Where(a => a.IsActiveReservation).Sum(a => a.Quantity);
    }

    private List<string> Olaylar(int tahsisId)
    {
        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);
        return uow.AuditEvents.GetByEntity(AuditEntityTypes.Allocation, tahsisId).Select(o => o.Action).ToList();
    }
}
