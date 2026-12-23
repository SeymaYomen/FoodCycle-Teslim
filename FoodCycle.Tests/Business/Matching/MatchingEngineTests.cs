using FoodCycle.Business.Accounting;
using FoodCycle.Business.Matching;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.ValueObjects;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Matching;

/// <summary>
/// FR-11…FR-13, BR-02…BR-08, DD-26, DD-39, DD-44 (P-4, P-7), DD-42 (P-1, R-08): saf eşleştirme motoru ve kuralları. Motor depo ve saat
/// okumadığından bütün testler bellek içi nesnelerle çalışır.
/// </summary>
public class MatchingEngineTests
{
    private static readonly DateTime Simdi = TestData.T0.AddHours(5);
    private static readonly MatchingEngine Motor = MatchingEngine.CreateDefault();

    // ---------- Sıralama (FR-12, R-08): öncelik → mesafe → talep zamanı → talep kimliği → kalem kimliği ----------

    [Fact]
    public void Siralama_OncelikMesafedenOnceGelir_YuksekOncelikliUzakTalepOnceDegerlendirilir()
    {
        var kalemler = new[] { Kalem(1, miktar: 1000m) };
        var yakinDusuk = Talep(10, miktar: 1m, oncelik: Priority.Low, x: 1, y: 0);
        var uzakYuksek = Talep(11, miktar: 1m, oncelik: Priority.High, x: 50, y: 0);
        var yakinOrta = Talep(12, miktar: 1m, oncelik: Priority.Medium, x: 2, y: 0);

        var sonuc = Motor.Match(kalemler, [yakinDusuk, uzakYuksek, yakinOrta], [], Simdi);

        Assert.Equal([11, 12, 10], sonuc.Select(o => o.NeedRequestId));
    }

    [Fact]
    public void Siralama_AyniOncelikteYakinOnceGelir_MesafeTalepZamanindanOnceGelir()
    {
        var kalemler = new[] { Kalem(1, miktar: 1000m) };
        var erkenUzak = Talep(10, miktar: 1m, olusturulma: Simdi.AddHours(-9), x: 30, y: 40);   // 50
        var gecYakin = Talep(11, miktar: 1m, olusturulma: Simdi.AddHours(-1), x: 3, y: 4);      // 5
        var ortaMesafe = Talep(12, miktar: 1m, olusturulma: Simdi.AddHours(-5), x: 6, y: 8);    // 10

        var sonuc = Motor.Match(kalemler, [erkenUzak, gecYakin, ortaMesafe], [], Simdi);

        Assert.Equal([11, 12, 10], sonuc.Select(o => o.NeedRequestId));
        Assert.Equal([5d, 10d, 50d], sonuc.Select(o => o.Distance));
    }

    [Fact]
    public void Siralama_OncelikVeMesafeEsitse_ErkenOlusturulanTalepOnceGelir_P1()
    {
        var kalemler = new[] { Kalem(1, miktar: 1000m) };
        var sonra = Talep(10, miktar: 1m, olusturulma: Simdi.AddHours(-1), x: 3, y: 4);
        var once = Talep(11, miktar: 1m, olusturulma: Simdi.AddHours(-2), x: 3, y: 4);
        var enErken = Talep(12, miktar: 1m, olusturulma: Simdi.AddHours(-3), x: 4, y: 3);

        var sonuc = Motor.Match(kalemler, [sonra, once, enErken], [], Simdi);

        Assert.Equal([12, 11, 10], sonuc.Select(o => o.NeedRequestId));
    }

    [Fact]
    public void Siralama_ZamanDaEsitse_KucukTalepKimligiOnceGelir()
    {
        var kalemler = new[] { Kalem(1, miktar: 1000m) };
        var zaman = Simdi.AddHours(-2);

        var sonuc = Motor.Match(
            kalemler,
            [Talep(30, miktar: 1m, olusturulma: zaman), Talep(10, miktar: 1m, olusturulma: zaman), Talep(20, miktar: 1m, olusturulma: zaman)],
            [],
            Simdi);

        Assert.Equal([10, 20, 30], sonuc.Select(o => o.NeedRequestId));
    }

    [Fact]
    public void Siralama_HerSeyEsitse_KucukKalemKimligiOnceGelir_StokSiraylaDagitilir()
    {
        // Aynı bağışçı konumu ve aynı ürün: 25 birimlik tek talep önce 1 numaralı kalemi, sonra 2 numaralıyı tüketir.
        var sonuc = Motor.Match([Kalem(2, miktar: 20m), Kalem(1, miktar: 10m)], [Talep(10, miktar: 25m)], [], Simdi);

        Assert.Equal([(1, 10m), (2, 15m)], sonuc.Select(o => (o.DonationItemId, o.Quantity)));
    }

    [Fact]
    public void Siralama_GirdiSirasindanBagimsizdir_ButunPermutasyonlardaAyniSonuc()
    {
        var kalemler = new[] { Kalem(1, miktar: 12m, x: 0, y: 0), Kalem(2, miktar: 7m, x: 9, y: 9), Kalem(3, miktar: 30m, x: 1, y: 1) };
        var talepler = new[]
        {
            Talep(10, miktar: 9m, oncelik: Priority.Medium, olusturulma: Simdi.AddHours(-3), x: 3, y: 4),
            Talep(11, miktar: 14m, oncelik: Priority.High, olusturulma: Simdi.AddHours(-1), x: 6, y: 8),
            Talep(12, miktar: 20m, oncelik: Priority.High, olusturulma: Simdi.AddHours(-2), x: 6, y: 8),
            Talep(13, miktar: 5m, oncelik: Priority.Low, olusturulma: Simdi.AddHours(-9), x: 0, y: 1)
        };
        var beklenen = Motor.Match(kalemler, talepler, [], Simdi);
        Assert.NotEmpty(beklenen);

        foreach (var kalemSirasi in Permutasyonlar(kalemler))
        {
            foreach (var talepSirasi in Permutasyonlar(talepler))
            {
                var sonuc = Motor.Match(kalemSirasi, talepSirasi, [], Simdi);
                Assert.Equal(beklenen, sonuc);
            }
        }
    }

    [Fact]
    public void Siralama_TekrarCalistirma_AyniGirdiAyniSonucuVerir()
    {
        var kalemler = new[] { Kalem(1, miktar: 30m) };
        var talepler = new[] { Talep(10, miktar: 20m, oncelik: Priority.High, x: 3, y: 4), Talep(11, miktar: 15m, oncelik: Priority.Medium, x: 6, y: 8) };

        Assert.Equal(Motor.Match(kalemler, talepler, [], Simdi), Motor.Match(kalemler, talepler, [], Simdi));
    }

    // ---------- Miktar: 30 → 20 + 10 (AT-01), kısmi, aynı çalıştırmada anında düşme ----------

    [Fact]
    public void Miktar_OtuzBirimIkiTalep_YirmiArtiOn_AT01()
    {
        var sonuc = Motor.Match(
            [Kalem(1, miktar: 30m)],
            [Talep(10, miktar: 20m, oncelik: Priority.High, x: 3, y: 4), Talep(11, miktar: 15m, oncelik: Priority.Medium, x: 6, y: 8)],
            [],
            Simdi);

        Assert.Equal(
            [(10, 20m, Priority.High, 5d), (11, 10m, Priority.Medium, 10d)],
            sonuc.Select(o => (o.NeedRequestId, o.Quantity, o.Priority, o.Distance)));
    }

    [Fact]
    public void Miktar_TalepKalemdenBuyukse_KismiTahsis_TalepKarsilanmazAmaKalemTukenir()
    {
        var sonuc = Motor.Match([Kalem(1, miktar: 12m)], [Talep(10, miktar: 20m)], [], Simdi);

        var oneri = Assert.Single(sonuc);
        Assert.Equal(12m, oneri.Quantity);
    }

    [Fact]
    public void Miktar_KalemTalepten_BuyukseTalepKapasitesiyleSinirlanir_AT06()
    {
        var sonuc = Motor.Match([Kalem(1, miktar: 50m)], [Talep(10, miktar: 15m)], [], Simdi);

        Assert.Equal(15m, Assert.Single(sonuc).Quantity);
    }

    [Fact]
    public void Miktar_KgOndalikliMiktarlarKorunur()
    {
        var sonuc = Motor.Match([Kalem(1, miktar: 2.75m, birim: Unit.Kg)], [Talep(10, miktar: 4.5m, birim: Unit.Kg)], [], Simdi);

        Assert.Equal(2.75m, Assert.Single(sonuc).Quantity);
    }

    [Fact]
    public void Miktar_AktifTahsisler_KalanVeAcikKapasiteyiDuser()
    {
        var mevcut = new[]
        {
            new AllocationEntry(1, 1, 99, 25m, AllocationStatus.Accepted),   // kalemde 25 aktif
            new AllocationEntry(2, 5, 10, 8m, AllocationStatus.Proposed)     // talepte 8 aktif (başka kalemden)
        };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi);

        Assert.Equal(5m, Assert.Single(sonuc).Quantity); // min(kalan 5, açık kapasite 12)
    }

    [Fact]
    public void Miktar_DeliveredVeDeliveryFailed_StogaDonmez_AcikKapasiteyiDDuserFDusmez()
    {
        var mevcut = new[]
        {
            new AllocationEntry(1, 1, 99, 10m, AllocationStatus.Delivered),
            new AllocationEntry(2, 1, 98, 10m, AllocationStatus.DeliveryFailed),
            new AllocationEntry(3, 7, 10, 5m, AllocationStatus.Delivered),      // talebe teslim edilen: Unmet 15
            new AllocationEntry(4, 8, 10, 5m, AllocationStatus.DeliveryFailed)  // F: karşılanmış sayılmaz, kapasiteden düşülmez
        };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi);

        Assert.Equal(10m, Assert.Single(sonuc).Quantity); // kalem: 30 − 10 − 10 = 10; talep açık kapasite: 15
    }

    [Fact]
    public void Miktar_DeliveryFailedKapasiteyiYenidenAcar_KalemdeStokVarsa()
    {
        var mevcut = new[] { new AllocationEntry(1, 7, 10, 8m, AllocationStatus.DeliveryFailed) };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi);

        Assert.Equal(20m, Assert.Single(sonuc).Quantity);
    }

    [Theory]
    [InlineData(AllocationStatus.Rejected)]
    [InlineData(AllocationStatus.Cancelled)]
    [InlineData(AllocationStatus.Expired)]
    public void Miktar_SerbestBirakanDurumlar_StokVeKapasiteyiDusmez(AllocationStatus durum)
    {
        var mevcut = new[] { new AllocationEntry(1, 1, 99, 30m, durum) };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi);

        Assert.Equal(20m, Assert.Single(sonuc).Quantity);
    }

    [Fact]
    public void Miktar_KalemTamamenTukenmisse_OneriYok()
    {
        var mevcut = new[]
        {
            new AllocationEntry(1, 1, 99, 20m, AllocationStatus.Proposed),
            new AllocationEntry(2, 1, 98, 10m, AllocationStatus.Delivered)
        };

        Assert.Empty(Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi));
    }

    [Fact]
    public void Miktar_TalepTamamenKarsilanmisVeyaRezerveEdilmisse_OneriYok()
    {
        var mevcut = new[]
        {
            new AllocationEntry(1, 8, 10, 12m, AllocationStatus.Delivered),
            new AllocationEntry(2, 9, 10, 8m, AllocationStatus.PickedUp)
        };

        Assert.Empty(Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi));
    }

    [Fact]
    public void Miktar_AyniCalistirmadaOnerilenStokIkiKezTahsisEdilmez()
    {
        var sonuc = Motor.Match(
            [Kalem(1, miktar: 30m)],
            [Talep(10, miktar: 30m, oncelik: Priority.High), Talep(11, miktar: 30m, oncelik: Priority.Medium), Talep(12, miktar: 30m, oncelik: Priority.Low)],
            [],
            Simdi);

        var oneri = Assert.Single(sonuc);
        Assert.Equal((10, 30m), (oneri.NeedRequestId, oneri.Quantity));
    }

    [Fact]
    public void Miktar_TahsisToplamlariHicbirKalemiVeTalebiAsmaz_VeNegatifDegerUretilmez()
    {
        var kalemler = new[] { Kalem(1, miktar: 17m), Kalem(2, miktar: 9m) };
        var talepler = new[] { Talep(10, miktar: 11m), Talep(11, miktar: 13m), Talep(12, miktar: 4m) };

        var sonuc = Motor.Match(kalemler, talepler, [], Simdi);

        Assert.All(sonuc, o => Assert.True(o.Quantity > 0));
        foreach (var kalem in kalemler)
        {
            Assert.True(sonuc.Where(o => o.DonationItemId == kalem.Item.Id).Sum(o => o.Quantity) <= kalem.Item.TotalQuantity);
        }

        foreach (var talep in talepler)
        {
            Assert.True(sonuc.Where(o => o.NeedRequestId == talep.Need.Id).Sum(o => o.Quantity) <= talep.Need.RequestedQuantity);
        }
    }

    [Fact]
    public void Miktar_AdetBirimindeOnerilenMiktarTamSayidir()
    {
        var sonuc = Motor.Match([Kalem(1, miktar: 7m), Kalem(2, miktar: 5m)], [Talep(10, miktar: 9m)], [], Simdi);

        Assert.All(sonuc, o => Assert.Equal(decimal.Truncate(o.Quantity), o.Quantity));
    }

    // ---------- Tutarsız veri: BR-06, BR-08, U ----------

    [Fact]
    public void Tutarsiz_KalemAsiriTahsisliyse_QuantityInvariantException_SessizceKabulEdilmez()
    {
        var mevcut = new[]
        {
            new AllocationEntry(1, 1, 98, 25m, AllocationStatus.Proposed),
            new AllocationEntry(2, 1, 99, 10m, AllocationStatus.Delivered)
        };

        Assert.Throws<QuantityInvariantException>(() => Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 5m)], mevcut, Simdi));
    }

    [Fact]
    public void Tutarsiz_TeslimTalebiAsiyorsa_QuantityInvariantException()
    {
        var mevcut = new[] { new AllocationEntry(1, 7, 10, 25m, AllocationStatus.Delivered) };

        Assert.Throws<QuantityInvariantException>(() => Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi));
    }

    [Fact]
    public void Tutarsiz_RezervasyonAcikKapasiteyiAsiyorsa_BR08_QuantityInvariantException()
    {
        var mevcut = new[]
        {
            new AllocationEntry(1, 7, 10, 15m, AllocationStatus.Delivered),
            new AllocationEntry(2, 8, 10, 10m, AllocationStatus.Proposed)
        };

        Assert.Throws<QuantityInvariantException>(() => Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi));
    }

    [Fact]
    public void Tanimsiz_UDurumu_StokuSerbestBirakmaz_AdayinKalemiVeyaTalebiVarsaHataVerir()
    {
        var tanimsiz = new[] { new AllocationEntry(1, 1, 99, 5m, (AllocationStatus)999) };

        Assert.Throws<QuantityInvariantException>(() => Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], tanimsiz, Simdi));
    }

    [Fact]
    public void Tanimsiz_UDurumuBaskaKalemdeyse_AlakasizKalemleriEngellemez()
    {
        var tanimsiz = new[] { new AllocationEntry(1, 77, 99, 5m, (AllocationStatus)999) };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], tanimsiz, Simdi);

        Assert.Equal(20m, Assert.Single(sonuc).Quantity);
    }

    [Fact]
    public void Tutarsiz_UygunOlmayanKalemdeAsiriTahsis_EngellemezCunkuAdayOlmaz()
    {
        var mevcut = new[] { new AllocationEntry(1, 2, 98, 99m, AllocationStatus.Proposed) }; // kalem 2: 99 > 5 toplam
        var kalemler = new[] { Kalem(1, miktar: 30m), Kalem(2, miktar: 5m, ad: "Pasta") };

        var sonuc = Motor.Match(kalemler, [Talep(10, miktar: 20m)], mevcut, Simdi);

        var oneri = Assert.Single(sonuc);
        Assert.Equal((1, 20m), (oneri.DonationItemId, oneri.Quantity));
    }

    // ---------- P-4: reddedilmiş ikili ----------

    [Fact]
    public void P4_RejectedIkiliYenidenOnerilmez_DigerTalepVeKalemlerleEslesmeDevamEder()
    {
        var mevcut = new[] { new AllocationEntry(1, 1, 10, 20m, AllocationStatus.Rejected) };
        var kalemler = new[] { Kalem(1, miktar: 30m), Kalem(2, miktar: 30m) };

        var sonuc = Motor.Match(kalemler, [Talep(10, miktar: 20m, oncelik: Priority.High), Talep(11, miktar: 10m, oncelik: Priority.Medium)], mevcut, Simdi);

        // (kalem 1, talep 10) yasak; talep 10 kalem 2 ile, talep 11 kalem 1 ile eşleşir.
        Assert.Equal([(2, 10, 20m), (1, 11, 10m)], sonuc.Select(o => (o.DonationItemId, o.NeedRequestId, o.Quantity)));
    }

    [Theory]
    [InlineData(AllocationStatus.Cancelled)]
    [InlineData(AllocationStatus.Expired)]
    public void P4_CancelledVeExpiredIkililerAyniPolitikayaTabiDegildir_YenidenOnerilebilir(AllocationStatus durum)
    {
        var mevcut = new[] { new AllocationEntry(1, 1, 10, 20m, durum) };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m)], mevcut, Simdi);

        var oneri = Assert.Single(sonuc);
        Assert.Equal((1, 10), (oneri.DonationItemId, oneri.NeedRequestId));
    }

    [Fact]
    public void P4_AktifTahsisiOlanIkili_Dislanmaz_SerbestKalanStokIleTamamlayiciOneriYapilabilir()
    {
        var mevcut = new[] { new AllocationEntry(1, 1, 10, 10m, AllocationStatus.Proposed) };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 15m)], mevcut, Simdi);

        Assert.Equal(5m, Assert.Single(sonuc).Quantity);
    }

    [Fact]
    public void P4_RejectedIkiliSonrasiBaskaKalemleKarsilanir_AyniRejectedKalemBaskaTalebeVerilir()
    {
        var mevcut = new[] { new AllocationEntry(1, 1, 10, 20m, AllocationStatus.Rejected) };

        var sonuc = Motor.Match([Kalem(1, miktar: 30m)], [Talep(10, miktar: 20m, oncelik: Priority.High), Talep(11, miktar: 20m, oncelik: Priority.Low)], mevcut, Simdi);

        var oneri = Assert.Single(sonuc);
        Assert.Equal((11, 20m), (oneri.NeedRequestId, oneri.Quantity));
    }

    // ---------- P-7: zaman uygunluğu ----------

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void P7_RequiredBySiniri_TamAndaVeOncesindeElenir_BirTickSonrasiUygun(long tickFarki, bool uygun)
    {
        var sonuc = Motor.Match([Kalem(1)], [Talep(10, requiredBy: Simdi.AddTicks(tickFarki))], [], Simdi);

        Assert.Equal(uygun, sonuc.Count == 1);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void P7_KalemSonKullanmaSiniri_TamAndaVeOncesindeElenir_BirTickSonrasiUygun(long tickFarki, bool uygun)
    {
        var sonuc = Motor.Match([Kalem(1, sonKullanma: Simdi.AddTicks(tickFarki), teslim: null)], [Talep(10)], [], Simdi);

        Assert.Equal(uygun, sonuc.Count == 1);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void P7_KalemTeslimSonTarihiSiniri_TamAndaVeOncesindeElenir_BirTickSonrasiUygun(long tickFarki, bool uygun)
    {
        var sonuc = Motor.Match([Kalem(1, sonKullanma: null, teslim: Simdi.AddTicks(tickFarki))], [Talep(10)], [], Simdi);

        Assert.Equal(uygun, sonuc.Count == 1);
    }

    [Fact]
    public void P7_KalemIkiTarihtenBiriGecmisse_EnErkenTarihBelirleyicidir()
    {
        // Teslim son tarihi geçmiş, son kullanma gelecekte: pencere boştur.
        var sonuc = Motor.Match([Kalem(1, sonKullanma: Simdi.AddDays(10), teslim: Simdi.AddMinutes(-1))], [Talep(10)], [], Simdi);

        Assert.Empty(sonuc);
    }

    [Fact]
    public void P7_PencereKesisimi_RequiredByKalemTarihindenErkenseOnuBelirler()
    {
        var kalem = Kalem(1, sonKullanma: Simdi.AddDays(10), teslim: Simdi.AddDays(5));

        var once = Motor.Match([kalem], [Talep(10, requiredBy: Simdi.AddDays(2))], [], Simdi);
        var sonra = Motor.Match([kalem], [Talep(10, requiredBy: Simdi.AddDays(2))], [], Simdi.AddDays(2));

        Assert.Single(once);
        Assert.Empty(sonra);
    }

    [Fact]
    public void P7_KalemdeHicSonTarihYoksa_KayitHataliOldugundanElenir()
    {
        var kalem = Kalem(1, tarihsiz: true);

        Assert.Empty(Motor.Match([kalem], [Talep(10)], [], Simdi));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void P7_UtcOlmayanTarih_DonusturulmedenElenir(DateTimeKind tur)
    {
        var yerelKalem = Kalem(1, sonKullanma: DateTime.SpecifyKind(Simdi.AddDays(10), tur), teslim: Simdi.AddDays(9));
        var yerelTalep = Talep(10, requiredBy: DateTime.SpecifyKind(Simdi.AddDays(10), tur));

        Assert.Empty(Motor.Match([yerelKalem], [Talep(11)], [], Simdi));
        Assert.Empty(Motor.Match([Kalem(2)], [yerelTalep], [], Simdi));
    }

    [Fact]
    public void P7_TalepOlusturulmaZamaniUygunlugu_Etkilemez_YalnizcaSiralamaDegeridir()
    {
        var sonuc = Motor.Match([Kalem(1)], [Talep(10, olusturulma: Simdi.AddDays(-400))], [], Simdi);

        Assert.Single(sonuc);
    }

    // P-7 kuralının kendisi (varsayılan motorda kalem tarihleri ayrıca ValidateItem ile de denetlendiğinden kural tek başına sınanır).

    private static readonly MatchingContext Baglam = new(Simdi, new HashSet<(int DonationItemId, int NeedRequestId)>());

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void ZamanKurali_KalemSonKullanmaSiniri_TamAndaDolmusSayilir(long tickFarki, bool uygun)
    {
        var aday = new MatchCandidate(Kalem(1, sonKullanma: Simdi.AddTicks(tickFarki), teslim: null), Talep(10));

        Assert.Equal(uygun, new TimeWindowEligibilityRule().IsEligible(aday, Baglam));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void ZamanKurali_KalemTeslimSonTarihiSiniri_TamAndaDolmusSayilir(long tickFarki, bool uygun)
    {
        var aday = new MatchCandidate(Kalem(1, sonKullanma: null, teslim: Simdi.AddTicks(tickFarki)), Talep(10));

        Assert.Equal(uygun, new TimeWindowEligibilityRule().IsEligible(aday, Baglam));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void ZamanKurali_RequiredBySiniri_TamAndaDolmusSayilir(long tickFarki, bool uygun)
    {
        var aday = new MatchCandidate(Kalem(1), Talep(10, requiredBy: Simdi.AddTicks(tickFarki)));

        Assert.Equal(uygun, new TimeWindowEligibilityRule().IsEligible(aday, Baglam));
    }

    [Fact]
    public void ZamanKurali_IkiKalemTarihindenEnErkeniVeRequiredByIleKesisimBelirler()
    {
        var kural = new TimeWindowEligibilityRule();
        var kalem = Kalem(1, sonKullanma: Simdi.AddDays(10), teslim: Simdi.AddDays(3));   // kalem son tarihi: +3 gün
        MatchingContext Zaman(DateTime an) => new(an, Baglam.RejectedPairs);

        // Pencere sonu = min(RequiredBy, kalem son tarihi).
        var gec = new MatchCandidate(kalem, Talep(10, requiredBy: Simdi.AddDays(5)));       // pencere sonu: +3 gün (kalem)
        Assert.True(kural.IsEligible(gec, Zaman(Simdi.AddDays(3).AddTicks(-1))));
        Assert.False(kural.IsEligible(gec, Zaman(Simdi.AddDays(3))));

        var erken = new MatchCandidate(kalem, Talep(10, requiredBy: Simdi.AddDays(2)));     // pencere sonu: +2 gün (talep)
        Assert.True(kural.IsEligible(erken, Zaman(Simdi.AddDays(2).AddTicks(-1))));
        Assert.False(kural.IsEligible(erken, Zaman(Simdi.AddDays(2))));
    }

    [Fact]
    public void ZamanKurali_SonTarihsizVeUtcOlmayanKayitlarElenir_DonusumYapilmaz()
    {
        var kural = new TimeWindowEligibilityRule();
        var yerel = DateTime.SpecifyKind(Simdi.AddDays(5), DateTimeKind.Local);

        Assert.False(kural.IsEligible(new MatchCandidate(Kalem(1, tarihsiz: true), Talep(10)), Baglam));
        Assert.False(kural.IsEligible(new MatchCandidate(Kalem(1, sonKullanma: yerel, teslim: null), Talep(10)), Baglam));
        Assert.False(kural.IsEligible(new MatchCandidate(Kalem(1), Talep(10, requiredBy: yerel)), Baglam));
        Assert.False(kural.IsEligible(new MatchCandidate(Kalem(1), Talep(10)), new MatchingContext(DateTime.SpecifyKind(Simdi, DateTimeKind.Local), Baglam.RejectedPairs)));
    }

    // ---------- Diğer uygunluk kuralları ----------

    [Theory]
    [InlineData("Ekmek", "ekmek", true)]
    [InlineData("  Ekmek ", "EKMEK", true)]
    [InlineData("Izgara  Köfte", "ızgara köfte", true)]
    [InlineData("ızgara köfte", "IZGARA KÖFTE", true)]
    [InlineData("Ekmek", "Pasta", false)]
    [InlineData("Ekmek", "Ekmekler", false)]
    public void Urun_KategoriVeNormalizeAdEsitligi_DD22(string kalemAdi, string talepAdi, bool eslesir)
    {
        var sonuc = Motor.Match([Kalem(1, ad: kalemAdi)], [Talep(10, ad: talepAdi)], [], Simdi);

        Assert.Equal(eslesir, sonuc.Count == 1);
    }

    [Fact]
    public void Urun_FarkliKategoriAyniAd_Elenir_AT04()
    {
        var sonuc = Motor.Match([Kalem(1, kategori: FoodCategory.BakeryGoods)], [Talep(10, kategori: FoodCategory.PackagedGoods)], [], Simdi);

        Assert.Empty(sonuc);
    }

    [Fact]
    public void Birim_FarkliBirimElenir_DonusumYapilmaz_AT04()
    {
        Assert.Empty(Motor.Match([Kalem(1, birim: Unit.Kg, miktar: 10m)], [Talep(10, birim: Unit.Adet)], [], Simdi));
        Assert.Empty(Motor.Match([Kalem(1, birim: Unit.Paket)], [Talep(10, birim: Unit.Adet)], [], Simdi));
    }

    [Theory]
    [InlineData(StorageCondition.Chilled, StorageCondition.Ambient)]
    [InlineData(StorageCondition.Ambient, StorageCondition.Chilled)]
    [InlineData(StorageCondition.Frozen, StorageCondition.Chilled)]
    public void Saklama_BirebirEsitOlmayanKosulElenir_SiraliKapasiteYok_AT16(StorageCondition kalem, StorageCondition talep)
    {
        var sonuc = Motor.Match([Kalem(1, saklama: kalem)], [Talep(10, saklama: talep)], [], Simdi);

        Assert.Empty(sonuc);
    }

    [Theory]
    [InlineData(StorageCondition.Ambient)]
    [InlineData(StorageCondition.Chilled)]
    [InlineData(StorageCondition.Frozen)]
    public void Saklama_AyniKosul_Eslesir(StorageCondition kosul)
    {
        Assert.Single(Motor.Match([Kalem(1, saklama: kosul)], [Talep(10, saklama: kosul)], [], Simdi));
    }

    [Fact]
    public void Saklama_SutUrunuOdaSicakligindaRafOmursuzBeyanla_GecersizKayitOlarakElenir()
    {
        var kalem = Kalem(1, kategori: FoodCategory.DairyProducts, ad: "Süt", saklama: StorageCondition.Ambient, rafOmurlu: false);

        var sonuc = Motor.Match([kalem], [Talep(10, kategori: FoodCategory.DairyProducts, ad: "Süt", saklama: StorageCondition.Ambient)], [], Simdi);

        Assert.Empty(sonuc);
    }

    [Fact]
    public void Aktiflik_PasifBagisciVeyaPasifAlici_Elenir_FR11()
    {
        Assert.Empty(Motor.Match([Kalem(1, bagisciAktif: false)], [Talep(10)], [], Simdi));
        Assert.Empty(Motor.Match([Kalem(1)], [Talep(10, aliciAktif: false)], [], Simdi));
        Assert.Single(Motor.Match([Kalem(1)], [Talep(10)], [], Simdi));
    }

    [Fact]
    public void GecerliKayit_EksikVeyaKaydedilmemisKayitlarElenir_DigerleriniEngellemez()
    {
        var eksikTalep = Talep(10, kategori: null);
        var kaydedilmemisTalep = Talep(0);
        var eksikKalem = Kalem(1, birim: null);
        var kaydedilmemisKalem = Kalem(0);
        var gecerliTalep = Talep(11, miktar: 20m);

        var sonuc = Motor.Match(
            [eksikKalem, kaydedilmemisKalem, Kalem(2, miktar: 30m)],
            [eksikTalep, kaydedilmemisTalep, gecerliTalep],
            [],
            Simdi);

        var oneri = Assert.Single(sonuc);
        Assert.Equal((2, 11, 20m), (oneri.DonationItemId, oneri.NeedRequestId, oneri.Quantity));
    }

    [Fact]
    public void GecerliKayit_SifirVeNegatifMiktar_Elenir()
    {
        Assert.Empty(Motor.Match([Kalem(1, miktar: 0m)], [Talep(10)], [], Simdi));
        Assert.Empty(Motor.Match([Kalem(1)], [Talep(10, miktar: -3m)], [], Simdi));
    }

    // ---------- Genişletilebilirlik ve girdi ----------

    [Fact]
    public void Motor_OzelUygunlukKuraliEklenebilir_VeSiralamaOlcutuDegistirilebilir()
    {
        var hicbirini = new MatchingEngine([new ReddedenKural()], [new PriorityRankingRule()]);
        var tersSirali = new MatchingEngine([new ProductEligibilityRule()], [new TersTalepKimligi()]);
        var kalemler = new[] { Kalem(1, miktar: 1000m) };
        var talepler = new[] { Talep(10, miktar: 1m), Talep(11, miktar: 1m) };

        Assert.Empty(hicbirini.Match(kalemler, talepler, [], Simdi));
        Assert.Equal([11, 10], tersSirali.Match(kalemler, talepler, [], Simdi).Select(o => o.NeedRequestId));
    }

    [Fact]
    public void Motor_NowUtcUtcDegilseIstisna_VeNullGirdilerReddedilir()
    {
        var yerel = DateTime.SpecifyKind(Simdi, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => Motor.Match([], [], [], yerel));
        Assert.Throws<ArgumentNullException>(() => Motor.Match(null!, [], [], Simdi));
        Assert.Throws<ArgumentNullException>(() => Motor.Match([], null!, [], Simdi));
        Assert.Throws<ArgumentNullException>(() => Motor.Match([], [], null!, Simdi));
        Assert.Throws<ArgumentNullException>(() => new MatchingEngine(null!, []));
        Assert.Throws<ArgumentNullException>(() => new MatchingEngine([], null!));
    }

    [Fact]
    public void Motor_GirdiNesneleriniDegistirmez()
    {
        var kalem = Kalem(1, miktar: 30m);
        var talep = Talep(10, miktar: 20m);
        var mevcut = new List<AllocationEntry> { new(1, 1, 99, 5m, AllocationStatus.Proposed) };

        Motor.Match([kalem], [talep], mevcut, Simdi);

        Assert.Equal(30m, kalem.Item.TotalQuantity);
        Assert.Equal(20m, talep.Need.RequestedQuantity);
        Assert.Equal(NeedRequestStatus.Open, talep.Need.Status);
        Assert.Single(mevcut);
    }

    [Fact]
    public void Motor_BosGirdilerdeBosSonucDoner()
    {
        Assert.Empty(Motor.Match([], [], [], Simdi));
        Assert.Empty(Motor.Match([Kalem(1)], [], [], Simdi));
        Assert.Empty(Motor.Match([], [Talep(10)], [], Simdi));
    }

    // ---------- Yardımcılar ----------

    private static MatchingItem Kalem(
        int id,
        decimal miktar = 30m,
        string ad = "Ekmek",
        FoodCategory? kategori = FoodCategory.BakeryGoods,
        Unit? birim = Unit.Adet,
        StorageCondition saklama = StorageCondition.Ambient,
        bool rafOmurlu = true,
        DateTime? sonKullanma = null,
        DateTime? teslim = null,
        bool tarihsiz = false,
        double x = 0,
        double y = 0,
        bool bagisciAktif = true)
    {
        // Tarih verilmezse ikisi de uzak gelecektedir; yalnızca biri verilirse diğeri boştur; tarihsiz: true ikisini de boş bırakır.
        var varsayilan = sonKullanma is null && teslim is null && !tarihsiz;
        var kalem = new DonationItem
        {
            Id = id,
            Category = kategori,
            ProductName = ad,
            TotalQuantity = miktar,
            Unit = birim,
            ExpiryAt = varsayilan ? Simdi.AddDays(30) : sonKullanma,
            DeliveryDeadline = varsayilan ? Simdi.AddDays(29) : teslim,
            StorageCondition = saklama,
            IsShelfStable = rafOmurlu
        };

        return new MatchingItem(kalem, 1, new Location(x, y), bagisciAktif);
    }

    private static MatchingNeed Talep(
        int id,
        decimal miktar = 20m,
        string ad = "Ekmek",
        FoodCategory? kategori = FoodCategory.BakeryGoods,
        Unit? birim = Unit.Adet,
        Priority? oncelik = Priority.High,
        StorageCondition saklama = StorageCondition.Ambient,
        DateTime? olusturulma = null,
        DateTime? requiredBy = null,
        double x = 0,
        double y = 0,
        bool aliciAktif = true)
    {
        var talep = new NeedRequest(2, olusturulma ?? Simdi.AddHours(-1))
        {
            Id = id,
            Category = kategori,
            ProductName = ad,
            RequestedQuantity = miktar,
            Unit = birim,
            Priority = oncelik,
            RequiredBy = requiredBy ?? Simdi.AddDays(20),
            AcceptedStorageCondition = saklama
        };

        return new MatchingNeed(talep, new Location(x, y), aliciAktif);
    }

    private static IEnumerable<T[]> Permutasyonlar<T>(T[] kaynak)
    {
        if (kaynak.Length <= 1)
        {
            yield return kaynak;
            yield break;
        }

        for (var i = 0; i < kaynak.Length; i++)
        {
            var kalan = kaynak.Where((_, j) => j != i).ToArray();
            foreach (var alt in Permutasyonlar(kalan))
            {
                yield return [kaynak[i], .. alt];
            }
        }
    }

    private sealed class ReddedenKural : IEligibilityRule
    {
        public string Name => "Hiçbirini kabul etmez";

        public bool IsEligible(MatchCandidate candidate, MatchingContext context) => false;
    }

    private sealed class TersTalepKimligi : IRankingRule
    {
        public string Name => "Büyük talep kimliği önce";

        public int Compare(MatchCandidate x, MatchCandidate y) => y.Need.Need.Id.CompareTo(x.Need.Need.Id);
    }
}
