using System.Globalization;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;
using FoodCycle.Tests.Support;

namespace FoodCycle.Tests.Rebuilding;

/// <summary>
/// DD-41: yeniden kurma, kimlik, durum ve tarihsel alanları kayıpsız korumalıdır. Her tipte
/// <c>Rebuild(ToRecord(x))</c>, <c>x</c> ile bütün genel özellikleri bakımından eşdeğer olmalıdır.
/// </summary>
public class EntityRebuilderRoundTripTests
{
    public static TheoryData<AllocationStatus> TahsisDurumlari()
    {
        var veri = new TheoryData<AllocationStatus>();
        foreach (var durum in Enum.GetValues<AllocationStatus>())
        {
            veri.Add(durum);
        }

        return veri;
    }

    public static TheoryData<UserRole, bool> KullaniciRolleri()
    {
        var veri = new TheoryData<UserRole, bool>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol, true);
            veri.Add(rol, false);
        }

        return veri;
    }

    // --- Tahsis ---

    [Theory]
    [MemberData(nameof(TahsisDurumlari))]
    public void Tahsis_HerDurumdaKayipsizGidisDonus(AllocationStatus durum)
    {
        var tahsis = TestData.NewAllocationIn(durum, 7);

        var kayit = EntityRebuilder.ToRecord(tahsis);
        var yeniden = EntityRebuilder.Rebuild(kayit);

        Assert.Equal(durum, kayit.Status);
        Assert.NotSame(tahsis, yeniden);
        EntityAssert.Equivalent(tahsis, yeniden);
        Assert.Equal(tahsis.IsActiveReservation, yeniden.IsActiveReservation);
    }

    [Fact]
    public void Tahsis_KayitTumAlanlariTasir()
    {
        var kayit = EntityRebuilder.ToRecord(TestData.NewAllocationIn(AllocationStatus.Assigned, 7));

        Assert.Equal(
            new AllocationRecord(7, 3, 5, 20m, TestData.T0, TestData.T0.AddHours(24), AllocationStatus.Assigned),
            kayit);
    }

    [Fact]
    public void Tahsis_KaydedilmemisKimlikSifirKorunur()
    {
        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(TestData.NewAllocationIn(AllocationStatus.Proposed)));

        Assert.Equal(0, yeniden.Id);
    }

    // --- Teslimat ---

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Teslimat_HerAsamadaKayipsizGidisDonus(int asama)
    {
        var teslimat = TestData.NewDeliveryAtStage(asama, 11);

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(teslimat));

        Assert.NotSame(teslimat, yeniden);
        EntityAssert.Equivalent(teslimat, yeniden);
    }

    [Fact]
    public void Teslimat_ZamanlarVeGonulluKorunur()
    {
        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(TestData.NewDeliveryAtStage(4, 11)));

        Assert.Equal(4, yeniden.VolunteerId);
        Assert.Equal(TestData.T0.AddHours(1), yeniden.AssignedAt);
        Assert.Equal(TestData.T0.AddHours(2), yeniden.PickedUpAt);
        Assert.Equal(TestData.T0.AddHours(3), yeniden.DropOffAt);
        Assert.Equal(TestData.T0.AddHours(4), yeniden.ConfirmedAt);
        Assert.All(
            new[] { yeniden.AssignedAt, yeniden.PickedUpAt, yeniden.DropOffAt, yeniden.ConfirmedAt },
            zaman => Assert.Equal(DateTimeKind.Utc, zaman!.Value.Kind));
    }

    // --- Talep ---

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Talep_AcikVeKapaliKayipsizGidisDonus(bool kapali)
    {
        var talep = TestData.NewNeed(5, kapali);

        var kayit = EntityRebuilder.ToRecord(talep);
        var yeniden = EntityRebuilder.Rebuild(kayit);

        Assert.Equal(kapali ? NeedRequestStatus.Closed : NeedRequestStatus.Open, kayit.Status);
        EntityAssert.Equivalent(talep, yeniden);
    }

    [Fact]
    public void Talep_BosTaslakKayipsizGidisDonus()
    {
        var talep = new NeedRequest(3, TestData.T0);

        EntityAssert.Equivalent(talep, EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(talep)));
    }

    [Fact]
    public void Talep_HerEnumDegeriKayipsizKorunur()
    {
        foreach (var kategori in Enum.GetValues<FoodCategory>())
        foreach (var birim in Enum.GetValues<Unit>())
        foreach (var oncelik in Enum.GetValues<Priority>())
        foreach (var saklama in Enum.GetValues<StorageCondition>())
        {
            var talep = new NeedRequest(2, TestData.T0)
            {
                Category = kategori,
                Unit = birim,
                Priority = oncelik,
                AcceptedStorageCondition = saklama,
                ProductName = "Ürün",
                RequestedQuantity = 1.5m,
                RequiredBy = TestData.T0.AddDays(1)
            };

            EntityAssert.Equivalent(talep, EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(talep)));
        }
    }

    // --- Bağış ve kalemler ---

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Bagis_KaydedilmisHalde_KalemlerleKayipsizGidisDonus(int kalemSayisi)
    {
        var bagis = TestData.SavedDonation(5, 1, kalemSayisi);

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(bagis));

        Assert.NotSame(bagis, yeniden);
        EntityAssert.Equivalent(bagis, yeniden);
        Assert.Equal(kalemSayisi, yeniden.Items.Count);
        Assert.All(yeniden.Items, kalem => Assert.Equal(5, kalem.DonationId));
    }

    [Fact]
    public void Bagis_KaydedilmemisHalde_KalemlerleKayipsizGidisDonus()
    {
        var bagis = TestData.NewDonation(1, 2);

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(bagis));

        EntityAssert.Equivalent(bagis, yeniden);
        Assert.Equal(0, yeniden.Id);
        Assert.All(yeniden.Items, kalem => Assert.Equal(0, kalem.Id));
    }

    [Fact]
    public void Bagis_KalemSirasiKorunur()
    {
        var kayit = EntityRebuilder.ToRecord(TestData.SavedDonation(5, 1, 3));

        var yeniden = EntityRebuilder.Rebuild(kayit);

        Assert.Equal([501, 502, 503], yeniden.Items.Select(k => k.Id).ToArray());
    }

    [Fact]
    public void Kalem_HerEnumDegeriVeBosAlanlarKayipsizKorunur()
    {
        var bagis = new Donation(1, TestData.T0) { Id = 8 };
        var sira = 1;
        foreach (var kategori in Enum.GetValues<FoodCategory>())
        foreach (var birim in Enum.GetValues<Unit>())
        foreach (var saklama in Enum.GetValues<StorageCondition>())
        {
            bagis.AddItem(new DonationItem
            {
                Id = sira++,
                DonationId = 8,
                Category = kategori,
                Unit = birim,
                StorageCondition = saklama,
                ProductName = "Ürün",
                TotalQuantity = 2.5m,
                ExpiryAt = null,
                DeliveryDeadline = TestData.T0.AddHours(5),
                IsShelfStable = sira % 2 == 0,
                PackagingInfo = null
            });
        }

        // Hiçbir alanı seçilmemiş taslak kalem.
        bagis.AddItem(new DonationItem { Id = sira, DonationId = 8 });

        EntityAssert.Equivalent(bagis, EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(bagis)));
    }

    [Fact]
    public void Kalem_MiktarOndalikHaneSayisiVeUtcKorunur()
    {
        var bagis = TestData.SavedDonation(5, 1, 1);
        bagis.Items[0].TotalQuantity = 2.50m;

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(bagis));

        Assert.Equal("2.50", yeniden.Items[0].TotalQuantity.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(DateTimeKind.Utc, yeniden.Items[0].ExpiryAt!.Value.Kind);
        Assert.Equal(DateTimeKind.Utc, yeniden.CreatedAt.Kind);
    }

    // --- Kullanıcı ---

    [Theory]
    [MemberData(nameof(KullaniciRolleri))]
    public void Kullanici_HerRolVeAktiflikteKayipsizGidisDonus(UserRole rol, bool aktif)
    {
        var kullanici = TestData.NewUser(rol, 6, aktif);

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(kullanici));

        Assert.Equal(kullanici.GetType(), yeniden.GetType());
        EntityAssert.Equivalent(kullanici, yeniden);
        Assert.Equal(aktif, yeniden.IsActive);
        Assert.Equal(kullanici.CanPerform(Permission.ViewStatistics), yeniden.CanPerform(Permission.ViewStatistics));
    }

    [Fact]
    public void Kullanici_KonumKesinDegerleriyleKorunur()
    {
        var donor = new Donor(1, "Ad", "a@example.com", "h", "Kurum", "Adres", new Location(0.1, -3.14159265358979), true);

        var yeniden = (Donor)EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(donor));

        Assert.Equal(0.1, yeniden.Location.X);
        Assert.Equal(-3.14159265358979, yeniden.Location.Y);
    }

    [Fact]
    public void Kullanici_PasifligiDegistirilmisNesneDeKorunur()
    {
        var gonullu = TestData.NewVolunteer(3);
        gonullu.Deactivate();

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(gonullu));

        Assert.False(yeniden.IsActive);
    }

    // --- Denetim olayı ---

    [Fact]
    public void DenetimOlayi_MetinlerKirpilmadanKayipsizGidisDonus()
    {
        var olay = TestData.NewAuditEvent(21);

        var yeniden = EntityRebuilder.Rebuild(EntityRebuilder.ToRecord(olay));

        EntityAssert.Equivalent(olay, yeniden);
        Assert.StartsWith("  ", yeniden.Description);
    }

    // --- Kayıt düzeyinde tutarlılık ---

    [Fact]
    public void KayitVarlikKayit_DegismezDondurur()
    {
        AllocationRecord tahsis = EntityRebuilder.ToRecord(TestData.NewAllocationIn(AllocationStatus.DeliveryFailed, 2));
        DeliveryRecord teslimat = EntityRebuilder.ToRecord(TestData.NewDeliveryAtStage(3, 2));
        NeedRequestRecord talep = EntityRebuilder.ToRecord(TestData.NewNeed(2, true));
        UserRecord kullanici = EntityRebuilder.ToRecord(TestData.NewRecipient(2, false));
        AuditEventRecord olay = EntityRebuilder.ToRecord(TestData.NewAuditEvent(2));

        Assert.Equal(tahsis, EntityRebuilder.ToRecord(EntityRebuilder.Rebuild(tahsis)));
        Assert.Equal(teslimat, EntityRebuilder.ToRecord(EntityRebuilder.Rebuild(teslimat)));
        Assert.Equal(talep, EntityRebuilder.ToRecord(EntityRebuilder.Rebuild(talep)));
        Assert.Equal(kullanici, EntityRebuilder.ToRecord(EntityRebuilder.Rebuild(kullanici)));
        Assert.Equal(olay, EntityRebuilder.ToRecord(EntityRebuilder.Rebuild(olay)));
    }

    [Fact]
    public void BagisKaydi_VarlikKayitDegismezDondurur()
    {
        var kayit = EntityRebuilder.ToRecord(TestData.SavedDonation(5, 1, 2));

        var tekrar = EntityRebuilder.ToRecord(EntityRebuilder.Rebuild(kayit));

        Assert.Equal(kayit.Id, tekrar.Id);
        Assert.Equal(kayit.Items, tekrar.Items);
    }
}
