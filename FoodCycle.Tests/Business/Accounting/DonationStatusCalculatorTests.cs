using FoodCycle.Business.Accounting;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Business.Accounting;

/// <summary>DD-23 karar tablosu ve senaryoları (AT-22, AT-31); DD-39: DeliveryFailed içeren kalem tamamlanmış olmaz.</summary>
public class DonationStatusCalculatorTests
{
    private static readonly DateTime T = TestData.T0;
    private static readonly DateTime Simdi = T.AddHours(1);        // kalem tarihleri geçmemiş
    private static readonly DateTime Gecmis = T.AddDays(3);        // kalem tarihleri geçmiş

    private static DonationItem Kalem(int id, decimal toplam, Unit birim = Unit.Adet) => new()
    {
        Id = id,
        DonationId = 9,
        TotalQuantity = toplam,
        Unit = birim,
        DeliveryDeadline = T.AddDays(1),
        ExpiryAt = T.AddDays(2)
    };

    private static Donation Bagis(params DonationItem[] kalemler)
    {
        var bagis = new Donation(1, T) { Id = 9 };
        foreach (var kalem in kalemler)
        {
            bagis.AddItem(kalem);
        }

        return bagis;
    }

    private static Allocation A(int id, int kalemId, decimal miktar, AllocationStatus durum) =>
        EntityRebuilder.Rebuild(new AllocationRecord(id, kalemId, 1, miktar, T, T.AddHours(24), durum));

    private static DonationDisplayStatus Hesapla(Donation bagis, DateTime simdi, params Allocation[] tahsisler) =>
        DonationStatusCalculator.Calculate(bagis, tahsisler, simdi);

    private static ItemStatusFlags B(bool tamamlandi = false, bool aktif = false, bool teslimli = false, bool acik = false) =>
        new(tamamlandi, aktif, teslimli, acik);

    // ---------------- DD-23 senaryoları: 30 ekmeklik tek kalem ----------------

    [Fact]
    public void HicTahsisYok_SuresiDolmamis_Open()
    {
        Assert.Equal(DonationDisplayStatus.Open, Hesapla(Bagis(Kalem(1, 30m)), Simdi));
    }

    [Fact]
    public void YalnizcaProposedOneri_InProgress()
    {
        Assert.Equal(DonationDisplayStatus.InProgress, Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 30m, AllocationStatus.Proposed)));
    }

    [Fact]
    public void Delivered20_Accepted10_InProgress()
    {
        Assert.Equal(
            DonationDisplayStatus.InProgress,
            Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 20m, AllocationStatus.Delivered), A(2, 1, 10m, AllocationStatus.Accepted)));
    }

    [Fact]
    public void Delivered20_Kalan10Bosta_SuresiDolmamis_PartiallyDelivered()
    {
        Assert.Equal(
            DonationDisplayStatus.PartiallyDelivered,
            Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 20m, AllocationStatus.Delivered)));
    }

    [Fact]
    public void Delivered30_Completed()
    {
        Assert.Equal(
            DonationDisplayStatus.Completed,
            Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 20m, AllocationStatus.Delivered), A(2, 1, 10m, AllocationStatus.Delivered)));
    }

    [Theory]
    [InlineData(AllocationStatus.Rejected)]
    [InlineData(AllocationStatus.Cancelled)]
    public void YalnizcaRejectedVeyaCancelled_KalanTam_Open(AllocationStatus durum)
    {
        Assert.Equal(DonationDisplayStatus.Open, Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 30m, durum)));
    }

    [Theory]
    [InlineData(AllocationStatus.Rejected)]
    [InlineData(AllocationStatus.Cancelled)]
    public void RejectedVeyaCancelledVeOncedenTeslimVar_PartiallyDelivered(AllocationStatus durum)
    {
        Assert.Equal(
            DonationDisplayStatus.PartiallyDelivered,
            Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 10m, AllocationStatus.Delivered), A(2, 1, 20m, durum)));
    }

    [Fact]
    public void SonKullanmaGecmis_HicTeslimVeAktifYok_Closed()
    {
        Assert.Equal(DonationDisplayStatus.Closed, Hesapla(Bagis(Kalem(1, 30m)), Gecmis));
    }

    [Fact]
    public void SonKullanmaGecmis_Delivered20_AktifYok_Closed()
    {
        Assert.Equal(DonationDisplayStatus.Closed, Hesapla(Bagis(Kalem(1, 30m)), Gecmis, A(1, 1, 20m, AllocationStatus.Delivered)));
    }

    [Fact]
    public void IkiKalem_BiriTamamenDelivered_DigerindeProposed_InProgress_ProposedRedde_PartiallyDelivered()
    {
        var bagis = Bagis(Kalem(1, 30m), Kalem(2, 10m));
        var teslim = A(1, 1, 30m, AllocationStatus.Delivered);

        Assert.Equal(DonationDisplayStatus.InProgress, Hesapla(bagis, Simdi, teslim, A(2, 2, 10m, AllocationStatus.Proposed)));
        Assert.Equal(DonationDisplayStatus.PartiallyDelivered, Hesapla(bagis, Simdi, teslim, A(2, 2, 10m, AllocationStatus.Rejected)));
    }

    // ---------------- Karma birim (AT-31) ----------------

    private static Donation ElmaVeEkmek() => Bagis(Kalem(1, 5m, Unit.Kg), Kalem(2, 20m, Unit.Adet));

    [Fact]
    public void KarmaBirim_TahsisYok_Open()
    {
        Assert.Equal(DonationDisplayStatus.Open, Hesapla(ElmaVeEkmek(), Simdi));
    }

    [Fact]
    public void KarmaBirim_ElmaDelivered_EkmekDelivered_Completed()
    {
        Assert.Equal(
            DonationDisplayStatus.Completed,
            Hesapla(ElmaVeEkmek(), Simdi, A(1, 1, 5m, AllocationStatus.Delivered), A(2, 2, 20m, AllocationStatus.Delivered)));
    }

    [Fact]
    public void KarmaBirim_ElmaDelivered_Ekmek15Delivered_5Cancelled_PartiallyDelivered()
    {
        Assert.Equal(
            DonationDisplayStatus.PartiallyDelivered,
            Hesapla(
                ElmaVeEkmek(),
                Simdi,
                A(1, 1, 5m, AllocationStatus.Delivered),
                A(2, 2, 15m, AllocationStatus.Delivered),
                A(3, 2, 5m, AllocationStatus.Cancelled)));
    }

    [Fact]
    public void KarmaBirim_ElmaDelivered_EkmekAccepted_InProgress()
    {
        Assert.Equal(
            DonationDisplayStatus.InProgress,
            Hesapla(ElmaVeEkmek(), Simdi, A(1, 1, 5m, AllocationStatus.Delivered), A(2, 2, 20m, AllocationStatus.Accepted)));
    }

    [Fact]
    public void KarmaBirim_ElmaDelivered_EkmekSuresiGecmisVeTahsissiz_Closed()
    {
        var bagis = Bagis(Kalem(1, 5m, Unit.Kg), Kalem(2, 20m, Unit.Adet));
        bagis.Items[0].DeliveryDeadline = T.AddDays(10);
        bagis.Items[0].ExpiryAt = T.AddDays(10);

        Assert.Equal(DonationDisplayStatus.Closed, Hesapla(bagis, Gecmis, A(1, 1, 5m, AllocationStatus.Delivered)));
    }

    /// <summary>
    /// AT-31'in sekiz senaryosu tek tabloda: (a)–(h) Elma 5 Kg ve Ekmek 20 Adet ile; (i) aynı oranlarla Elma 20 Kg ve Ekmek 5 Adet ile
    /// ((e)'de Ekmek için 4 Delivered + 1 Cancelled). Sonuçlar iki miktar setinde aynıdır; Kg ve Adet hiçbir hesapta toplanmaz.
    /// </summary>
    [Theory]
    [InlineData(5, 20, 15, 5)]
    [InlineData(20, 5, 4, 1)]
    public void AT31_KarmaBirim_SekizSenaryo_IkiMiktarSetindeAyniSonuc(int elma, int ekmek, int ekmekTeslim, int ekmekIptal)
    {
        Donation B() => Bagis(Kalem(1, elma, Unit.Kg), Kalem(2, ekmek, Unit.Adet));
        var ekmekSuresiGecmis = B();
        ekmekSuresiGecmis.Items[0].DeliveryDeadline = T.AddDays(10);
        ekmekSuresiGecmis.Items[0].ExpiryAt = T.AddDays(10);

        DonationDisplayStatus[] sonuclar =
        [
            Hesapla(B(), Simdi),
            Hesapla(B(), Simdi, A(1, 1, elma, AllocationStatus.Proposed)),
            Hesapla(B(), Simdi, A(1, 1, elma, AllocationStatus.Delivered)),
            Hesapla(B(), Simdi, A(1, 1, elma, AllocationStatus.Delivered), A(2, 2, ekmek, AllocationStatus.Delivered)),
            Hesapla(B(), Simdi, A(1, 1, elma, AllocationStatus.Delivered), A(2, 2, ekmekTeslim, AllocationStatus.Delivered),
                A(3, 2, ekmekIptal, AllocationStatus.Cancelled)),
            Hesapla(B(), Simdi, A(1, 1, elma, AllocationStatus.Delivered), A(2, 2, ekmek, AllocationStatus.Accepted)),
            Hesapla(ekmekSuresiGecmis, Gecmis, A(1, 1, elma, AllocationStatus.Delivered)),
            Hesapla(B(), Simdi, A(1, 1, elma, AllocationStatus.Rejected), A(2, 2, ekmek, AllocationStatus.Delivered))
        ];

        Assert.Equal(
            [
                DonationDisplayStatus.Open, DonationDisplayStatus.InProgress, DonationDisplayStatus.PartiallyDelivered,
                DonationDisplayStatus.Completed, DonationDisplayStatus.PartiallyDelivered, DonationDisplayStatus.InProgress,
                DonationDisplayStatus.Closed, DonationDisplayStatus.PartiallyDelivered
            ],
            sonuclar);
    }

    // ---------------- DD-39: DeliveryFailed ----------------

    [Fact]
    public void Delivered20_DeliveryFailed10_Completed_Degildir_Closed()
    {
        var bagis = Bagis(Kalem(1, 30m));
        var tahsisler = new[] { A(1, 1, 20m, AllocationStatus.Delivered), A(2, 1, 10m, AllocationStatus.DeliveryFailed) };

        Assert.Equal(DonationDisplayStatus.Closed, Hesapla(bagis, Simdi, tahsisler));
        Assert.Equal(DonationDisplayStatus.Closed, Hesapla(bagis, Gecmis, tahsisler));
        Assert.NotEqual(DonationDisplayStatus.Completed, Hesapla(bagis, Simdi, tahsisler));
    }

    [Fact]
    public void TamamenDeliveryFailed_Completed_Degildir_Closed()
    {
        Assert.Equal(DonationDisplayStatus.Closed, Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 30m, AllocationStatus.DeliveryFailed)));
    }

    [Fact]
    public void DeliveryFailedIleAyriAktifTahsis_InProgress()
    {
        Assert.Equal(
            DonationDisplayStatus.InProgress,
            Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 10m, AllocationStatus.DeliveryFailed), A(2, 1, 20m, AllocationStatus.Assigned)));
    }

    // ---------------- DD-05 / DD-23 notları ----------------

    [Fact]
    public void SuresiDolmusAmaIslenmemisProposed_AktifKalir_InProgress()
    {
        var gecmisSureli = EntityRebuilder.Rebuild(new AllocationRecord(1, 1, 1, 30m, T, T.AddHours(-24), AllocationStatus.Proposed));

        Assert.Equal(DonationDisplayStatus.InProgress, Hesapla(Bagis(Kalem(1, 30m)), Simdi, gecmisSureli));
    }

    [Theory]
    [InlineData(AllocationStatus.PickedUp)]
    [InlineData(AllocationStatus.AwaitingConfirmation)]
    public void PickedUpVeAwaitingConfirmation_InProgressSayilir(AllocationStatus durum)
    {
        Assert.Equal(DonationDisplayStatus.InProgress, Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 30m, durum)));
    }

    [Fact]
    public void BaskaKalemlereAitTahsisler_YokSayilir()
    {
        Assert.Equal(DonationDisplayStatus.Open, Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 77, 30m, AllocationStatus.Delivered)));
    }

    // ---------------- Kalem bayrakları ----------------

    [Fact]
    public void FlagsFor_20Delivered10Failed_TamamlanmisDegildir()
    {
        var bayrak = DonationStatusCalculator.FlagsFor(new ItemQuantities(30m, 0m, 20m, 10m, 0m), T.AddDays(1), Simdi);

        Assert.False(bayrak.Completed);
        Assert.True(bayrak.Delivered);
        Assert.False(bayrak.Open);
    }

    [Fact]
    public void FlagsFor_TamTeslim_Tamamlanmistir()
    {
        var bayrak = DonationStatusCalculator.FlagsFor(new ItemQuantities(30m, 0m, 30m, 0m, 0m), null, Simdi);

        Assert.Equal(B(tamamlandi: true, teslimli: true), bayrak);
    }

    [Fact]
    public void FlagsFor_TanimsizTahsisVarsa_TamamlanmisSayilmaz()
    {
        var bayrak = DonationStatusCalculator.FlagsFor(new ItemQuantities(30m, 0m, 30m, 0m, 1m), null, Simdi);

        Assert.False(bayrak.Completed);
    }

    [Fact]
    public void FlagsFor_AktifVeTeslimliBayraklari()
    {
        var bayrak = DonationStatusCalculator.FlagsFor(new ItemQuantities(30m, 5m, 10m, 0m, 0m), null, Simdi);

        Assert.True(bayrak.Active);
        Assert.True(bayrak.Delivered);
        Assert.True(bayrak.Open);
        Assert.False(bayrak.Completed);
    }

    [Fact]
    public void FlagsFor_Acik_KalanPozitifVeSureGecmemisseDogru_SinirDavranisi()
    {
        var q = new ItemQuantities(30m, 0m, 0m, 0m, 0m);
        var son = T.AddDays(1);

        Assert.True(DonationStatusCalculator.FlagsFor(q, son, son.AddTicks(-1)).Open);
        Assert.False(DonationStatusCalculator.FlagsFor(q, son, son).Open);
        Assert.False(DonationStatusCalculator.FlagsFor(q, son, son.AddTicks(1)).Open);
    }

    [Fact]
    public void FlagsFor_SonTarihYoksa_KalanPozitifseAcik_KalanSifirsaDegil()
    {
        Assert.True(DonationStatusCalculator.FlagsFor(new ItemQuantities(30m, 0m, 0m, 0m, 0m), null, Simdi).Open);
        Assert.False(DonationStatusCalculator.FlagsFor(new ItemQuantities(30m, 30m, 0m, 0m, 0m), null, Simdi).Open);
    }

    [Fact]
    public void FlagsFor_UtcOlmayanZaman_Reddedilir()
    {
        var q = new ItemQuantities(30m, 0m, 0m, 0m, 0m);
        var yerel = DateTime.SpecifyKind(Simdi, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.FlagsFor(q, null, yerel));
        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.FlagsFor(q, T.AddDays(1), yerel));
        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.FlagsFor(q, DateTime.SpecifyKind(T.AddDays(1), DateTimeKind.Unspecified), Simdi));
    }

    // ---------------- Karar tablosu (bayraklarla) ----------------

    [Fact]
    public void Tablo_Kural1_ButunKalemlerTamamlanmis_Completed()
    {
        Assert.Equal(DonationDisplayStatus.Completed, DonationStatusCalculator.Calculate([B(tamamlandi: true, teslimli: true), B(tamamlandi: true, teslimli: true)]));
    }

    [Fact]
    public void Tablo_Kural2_EnAzBirAktif_InProgress_VeCompletedenSonraGelir()
    {
        Assert.Equal(DonationDisplayStatus.InProgress, DonationStatusCalculator.Calculate([B(tamamlandi: true, teslimli: true), B(aktif: true, acik: true)]));
    }

    [Fact]
    public void Tablo_Kural3_AcikVeTeslimli_PartiallyDelivered()
    {
        Assert.Equal(DonationDisplayStatus.PartiallyDelivered, DonationStatusCalculator.Calculate([B(teslimli: true), B(acik: true)]));
        Assert.Equal(DonationDisplayStatus.PartiallyDelivered, DonationStatusCalculator.Calculate([B(teslimli: true, acik: true)]));
    }

    [Fact]
    public void Tablo_Kural4_AcikVeTeslimYok_Open()
    {
        Assert.Equal(DonationDisplayStatus.Open, DonationStatusCalculator.Calculate([B(acik: true), B(acik: true)]));
    }

    [Fact]
    public void Tablo_Kural5_HicbiriUymazsa_Closed()
    {
        Assert.Equal(DonationDisplayStatus.Closed, DonationStatusCalculator.Calculate([B()]));
        Assert.Equal(DonationDisplayStatus.Closed, DonationStatusCalculator.Calculate([B(teslimli: true)]));
    }

    [Fact]
    public void Tablo_AktifOlmayanAcikKalemler_TeslimliKalemleBirlikte_PartiallyDeliveredDir()
    {
        Assert.Equal(DonationDisplayStatus.PartiallyDelivered, DonationStatusCalculator.Calculate([B(tamamlandi: true, teslimli: true), B(acik: true)]));
    }

    [Fact]
    public void Calculate_KalemsizVeNull_Reddedilir()
    {
        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.Calculate(Array.Empty<ItemStatusFlags>()));
        Assert.Throws<ArgumentNullException>(() => DonationStatusCalculator.Calculate((IReadOnlyCollection<ItemStatusFlags>)null!));
    }

    // ---------------- Kaydedilmemiş taslaklar ve girdi doğrulaması ----------------

    [Fact]
    public void KaydedilmemisBagis_Id0_ArgumentException()
    {
        var taslak = TestData.NewDonation(1, 1);

        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.Calculate(taslak, [], Simdi));
    }

    [Fact]
    public void KaydedilmisBagisteKaydedilmemisKalem_ArgumentException()
    {
        var bagis = new Donation(1, T) { Id = 9 };
        bagis.AddItem(new DonationItem { Id = 0, DonationId = 9, TotalQuantity = 5m });

        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.Calculate(bagis, [], Simdi));
    }

    [Fact]
    public void KalemsizKaydedilmisBagis_ArgumentException_BuBirKayitYasagiDegilYalnizcaGorunumHesabidir()
    {
        var bos = new Donation(1, T) { Id = 9 };

        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.Calculate(bos, [], Simdi));
    }

    [Fact]
    public void NullArgumanlar_VeNullTahsis_Reddedilir()
    {
        var bagis = Bagis(Kalem(1, 30m));

        Assert.Throws<ArgumentNullException>(() => DonationStatusCalculator.Calculate((Donation)null!, [], Simdi));
        Assert.Throws<ArgumentNullException>(() => DonationStatusCalculator.Calculate(bagis, null!, Simdi));
        Assert.Throws<ArgumentException>(() => DonationStatusCalculator.Calculate(bagis, [null!], Simdi));
    }

    [Fact]
    public void UtcOlmayanZaman_Reddedilir()
    {
        Assert.Throws<ArgumentException>(() => Hesapla(Bagis(Kalem(1, 30m)), DateTime.SpecifyKind(Simdi, DateTimeKind.Local)));
    }

    [Fact]
    public void AsiriTahsisliVeriyle_HesapYineDeCalisir_NegatifKalanAcikSayilmaz()
    {
        // 30'luk kalemde 40 aktif: Kalan −10; Açık değil, Aktif var → InProgress. Tutarsızlığı bildirmek EnsureConsistent'ın işidir.
        var durum = Hesapla(Bagis(Kalem(1, 30m)), Simdi, A(1, 1, 40m, AllocationStatus.Accepted));

        Assert.Equal(DonationDisplayStatus.InProgress, durum);
    }

    [Fact]
    public void Hesap_BagisiKalemleriVeTahsisleriDegistirmez()
    {
        var bagis = Bagis(Kalem(1, 30m), Kalem(2, 10m));
        var tahsisler = new[] { A(1, 1, 20m, AllocationStatus.Delivered), A(2, 2, 10m, AllocationStatus.Proposed) };
        var kayitOnce = (EntityRebuilder.ToRecord(bagis), tahsisler.Select(EntityRebuilder.ToRecord).ToList());

        _ = Hesapla(bagis, Simdi, tahsisler);

        Assert.Equal(kayitOnce.Item1.Items, EntityRebuilder.ToRecord(bagis).Items);
        Assert.Equal(kayitOnce.Item2, tahsisler.Select(EntityRebuilder.ToRecord).ToList());
    }

    [Fact]
    public void BirIkinciKaleminDonationIdsiBagisIleUyumluOlmayanDurumKurulamaz_EntitiesZatenEngeller()
    {
        var bagis = new Donation(1, T) { Id = 9 };

        Assert.Throws<ArgumentException>(() => bagis.AddItem(new DonationItem { Id = 1, DonationId = 8, TotalQuantity = 5m }));
    }
}
