using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Support;

/// <summary>
/// Yalnızca <b>sahte depoya özgü</b> davranışlar: hata enjeksiyonu, başarısız commit sonrası kilit ve kısmi veri,
/// anlık görüntü ve klon izolasyonu. Bunlar gerçek SQLite transaction, kilit ve eşzamanlılık güvenliğini kanıtlamaz;
/// yalnızca sahte deponun, Business testlerinde güvenilir bir test aracı olduğunu gösterir.
/// </summary>
[Trait("Depo", "Sahte")]
public class InMemoryStoreTests
{
    private static Allocation YeniTahsis() => new(3, 5, 20m, TestData.T0, TestData.T0.AddHours(24));

    private static (InMemoryStore Store, InMemoryUnitOfWorkFactory Factory) Kur(TimeSpan? kilitSuresi = null)
    {
        var store = new InMemoryStore(kilitSuresi ?? TimeSpan.FromMilliseconds(100));
        return (store, new InMemoryUnitOfWorkFactory(store));
    }

    // --- Hata enjeksiyonu ve geri alma ---

    [Fact]
    public void YazimHatasi_CokluDepoIsleminde_HicbirSeyKalmaz_VeKilitBirakilir()
    {
        var (store, factory) = Kur();
        store.BeforeWrite = islem =>
        {
            if (islem == "AuditEvents.Add")
            {
                throw new InvalidOperationException("Enjekte edilen hata.");
            }
        };

        using (var yazma = factory.Begin(UnitOfWorkMode.Write))
        {
            var tahsis = yazma.Allocations.Add(YeniTahsis());

            Assert.Throws<InvalidOperationException>(() =>
                yazma.AuditEvents.Add(new AuditEvent("Allocation", tahsis.Id, "Propose", 4, TestData.T0, "Öneri.")));
        }

        store.BeforeWrite = null;
        using var okuma = factory.Begin(UnitOfWorkMode.Read);
        Assert.Empty(okuma.Allocations.GetAll());
        Assert.Empty(okuma.AuditEvents.GetAll());
        Assert.Equal(0, store.CommitCount);

        using var yeniYazma = factory.Begin(UnitOfWorkMode.Write);
        Assert.Equal(UnitOfWorkMode.Write, yeniYazma.Mode);
    }

    [Fact]
    public void CommitHatasi_YayimlanmisDurumuDegistirmez_KilidiBirakir_KismiVeriBirakmaz()
    {
        var (store, factory) = Kur();
        using (var oncesi = factory.Begin(UnitOfWorkMode.Write))
        {
            oncesi.Allocations.Add(YeniTahsis());
            oncesi.Commit();
        }

        store.BeforeWrite = islem =>
        {
            if (islem == "Commit")
            {
                throw new InvalidOperationException("Enjekte edilen commit hatası.");
            }
        };

        var yazma = factory.Begin(UnitOfWorkMode.Write);
        var tahsis = yazma.Allocations.Add(YeniTahsis());
        yazma.AuditEvents.Add(new AuditEvent("Allocation", tahsis.Id, "Propose", 4, TestData.T0, "Öneri."));

        Assert.Throws<InvalidOperationException>(yazma.Commit);

        store.BeforeWrite = null;

        // Kilit hemen alınabilir; yayımlanmış durum yalnızca ilk commit'i içerir.
        using var yeniYazma = factory.Begin(UnitOfWorkMode.Write);
        Assert.Single(yeniYazma.Allocations.GetAll());
        Assert.Empty(yeniYazma.AuditEvents.GetAll());
        Assert.Equal(1, store.CommitCount);

        yazma.Dispose();
    }

    [Fact]
    public void BasarisizCommitSonrasi_IsBirligiYenidenCommitEdilemezVeKullanilamaz()
    {
        var (store, factory) = Kur();
        store.BeforeWrite = islem =>
        {
            if (islem == "Commit")
            {
                throw new InvalidOperationException("Enjekte edilen commit hatası.");
            }
        };

        var yazma = factory.Begin(UnitOfWorkMode.Write);
        Assert.Throws<InvalidOperationException>(yazma.Commit);

        store.BeforeWrite = null;
        Assert.Throws<InvalidOperationException>(yazma.Commit);
        Assert.ThrowsAny<InvalidOperationException>(() => yazma.Allocations.GetAll());
        yazma.Dispose();
        yazma.Dispose();
    }

    [Fact]
    public void UsingIcindeIstisna_KilidiBirakir()
    {
        var (_, factory) = Kur();

        try
        {
            using var yazma = factory.Begin(UnitOfWorkMode.Write);
            yazma.Allocations.Add(YeniTahsis());
            throw new InvalidOperationException("İş mantığı hatası.");
        }
        catch (InvalidOperationException)
        {
        }

        using var sonraki = factory.Begin(UnitOfWorkMode.Write);
        Assert.Empty(sonraki.Allocations.GetAll());
    }

    [Fact]
    public void BeforeWrite_YazmaOperasyonAdlariniSirasiylaBildirir_OkumadaCagrilmaz()
    {
        var (store, factory) = Kur();
        var cagrilar = new List<string>();
        store.BeforeWrite = cagrilar.Add;

        using (var okuma = factory.Begin(UnitOfWorkMode.Read))
        {
            _ = okuma.Allocations.GetAll();
        }

        Assert.Empty(cagrilar);

        using var yazma = factory.Begin(UnitOfWorkMode.Write);
        var tahsis = yazma.Allocations.Add(YeniTahsis());
        yazma.AuditEvents.Add(new AuditEvent("Allocation", tahsis.Id, "Propose", 4, TestData.T0, "Öneri."));
        yazma.Commit();

        Assert.Equal(["Allocations.Add", "AuditEvents.Add", "Commit"], cagrilar);
    }

    [Fact]
    public void CommitCount_YalnizcaBasariliCommitleriSayar()
    {
        var (store, factory) = Kur();

        using (var a = factory.Begin(UnitOfWorkMode.Write))
        {
            a.Commit();
        }

        using (var b = factory.Begin(UnitOfWorkMode.Write))
        {
            // commit edilmedi
        }

        using (var c = factory.Begin(UnitOfWorkMode.Read))
        {
            Assert.Throws<InvalidOperationException>(c.Commit);
        }

        Assert.Equal(1, store.CommitCount);
    }

    // --- Anlık görüntü ve klon izolasyonu ---

    [Fact]
    public void OkumaIsBirligi_BeginAninaAitAnlikGoruntuyuKullanir()
    {
        var (_, factory) = Kur();
        using var okuma = factory.Begin(UnitOfWorkMode.Read);

        using (var yazma = factory.Begin(UnitOfWorkMode.Write))
        {
            yazma.Allocations.Add(YeniTahsis());
            yazma.Commit();
        }

        // Sahte deponun anlık görüntü davranışı; sözleşme bunu şart koşmaz (SQLite'ta mod ayarına bağlıdır).
        Assert.Empty(okuma.Allocations.GetAll());
    }

    [Fact]
    public void Snapshot_BagimsizKlondur_DisaridanDegistirmeYayimlanmisDurumuEtkilemez()
    {
        var (store, factory) = Kur();
        using (var yazma = factory.Begin(UnitOfWorkMode.Write))
        {
            yazma.Allocations.Add(YeniTahsis());
            yazma.Commit();
        }

        var kopya = store.Snapshot();
        kopya.Allocations.Clear();

        Assert.Single(store.Snapshot().Allocations);
    }

    [Fact]
    public void YayimlanmisDurum_CommitSonrasiIsBirligiTarafindanDegistirilemez()
    {
        var (store, factory) = Kur();
        var yazma = factory.Begin(UnitOfWorkMode.Write);
        yazma.Allocations.Add(YeniTahsis());
        yazma.Commit();

        var yayimlanan = store.Snapshot();

        Assert.ThrowsAny<InvalidOperationException>(() => yazma.Allocations.Add(YeniTahsis()));
        yazma.Dispose();
        Assert.Single(store.Snapshot().Allocations);
        Assert.Equal(yayimlanan.NextAllocationId, store.Snapshot().NextAllocationId);
    }

    [Fact]
    public void KimlikSayaclari_CommitSonrasiDevamEder_VeGeriAlinanIsBirligiYayimlanmazlar()
    {
        var (_, factory) = Kur();

        using (var a = factory.Begin(UnitOfWorkMode.Write))
        {
            Assert.Equal(1, a.Allocations.Add(YeniTahsis()).Id);
            a.Commit();
        }

        using (var atilan = factory.Begin(UnitOfWorkMode.Write))
        {
            atilan.Allocations.Add(YeniTahsis());
        }

        using var b = factory.Begin(UnitOfWorkMode.Write);
        Assert.Equal(2, b.Allocations.Add(YeniTahsis()).Id);
    }

    // --- Kilit ---

    [Fact]
    public void KilitZamanAsimi_YapilandirilabilirVeIletiAnlasilirdir()
    {
        var (store, factory) = Kur(TimeSpan.FromMilliseconds(30));
        using var birinci = factory.Begin(UnitOfWorkMode.Write);

        var hata = Assert.Throws<StoreBusyException>(() => factory.Begin(UnitOfWorkMode.Write));

        Assert.Contains("meşgul", hata.Message);
        Assert.Equal(TimeSpan.FromMilliseconds(30), store.LockTimeout);
    }

    [Fact]
    public void TanimsizMod_Reddedilir()
    {
        var (_, factory) = Kur();

        Assert.Throws<ArgumentOutOfRangeException>(() => factory.Begin((UnitOfWorkMode)9));
    }

    // --- Seed ---

    [Fact]
    public void SeedUsers_YayimlanmisDurumaEklenir_OkumaIsBirligiGorur()
    {
        var (store, factory) = Kur();

        store.SeedUsers(TestData.NewDonor(1), TestData.NewAdmin(4));

        using var okuma = factory.Begin(UnitOfWorkMode.Read);
        Assert.Equal([1, 4], okuma.Users.GetAll().Select(k => k.Id).ToArray());
    }

    [Fact]
    public void SeedUsers_AyniKimligiReddeder_VeYayimlanmisDurumuBozmaz()
    {
        var (store, factory) = Kur();
        store.SeedUsers(TestData.NewDonor(1));

        Assert.Throws<ArgumentException>(() => store.SeedUsers(TestData.NewAdmin(4), TestData.NewRecipient(1)));

        using var okuma = factory.Begin(UnitOfWorkMode.Read);
        Assert.Equal([1], okuma.Users.GetAll().Select(k => k.Id).ToArray());
    }
}
