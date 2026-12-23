using System.Globalization;
using FoodCycle.Business.Authentication;
using FoodCycle.Business.Common;
using FoodCycle.Business.Reservations;
using FoodCycle.Business.Security;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Allocations;
using FoodCycle.Entities.Audit;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using FoodCycle.Entities.Requests;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.Sqlite;

namespace FoodCycle.Tests.Integration.Sqlite;

/// <summary>
/// Faz 4 (DD-46): gerçek SQLite'ta kayıpsız gidiş-dönüş (decimal, UTC), yeniden açınca kalıcılık (AT-15), e-posta eşleştirmesi (P-14) ve bozuk
/// satırların <see cref="EntityRebuilder"/> ile güvenli reddi.
/// </summary>
[Trait("Depo", "SQLite")]
public sealed class SqlitePersistenceTests : IDisposable
{
    private readonly SqliteTestDatabase _db = new();

    public SqlitePersistenceTests()
    {
        _db.Store.SeedUsersIfMissing([TestData.NewDonor(1), TestData.NewRecipient(2), TestData.NewVolunteer(3), TestData.NewAdmin(4)]);
    }

    public void Dispose() => _db.Dispose();

    // ---------- decimal ve UTC ----------

    public static TheoryData<string> Miktarlar() =>
    [
        "0.0000000000000000000000000001",
        "0.5",
        "2.50",
        "12.345",
        "30",
        "1234567890123456789.123456789",
        "79228162514264337593543950335"
    ];

    [Theory]
    [MemberData(nameof(Miktarlar))]
    public void Decimal_KalemTalepVeTahsisMiktarlari_KayipsizSaklanir_MetinOlarakTutulur(string metin)
    {
        var miktar = decimal.Parse(metin, CultureInfo.InvariantCulture);

        int kalemId, talepId, tahsisId;
        using (var uow = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            var bagis = new Donation(1, TestData.T0);
            var kalem = TestData.NewItem();
            kalem.Unit = Unit.Kg;
            kalem.TotalQuantity = miktar;
            bagis.AddItem(kalem);
            kalemId = uow.Donations.Add(bagis).Items[0].Id;
            var talep = TestData.NewNeed(quantity: miktar);
            talep.Unit = Unit.Kg;
            talepId = uow.NeedRequests.Add(talep).Id;
            tahsisId = uow.Allocations.Add(new Allocation(kalemId, talepId, miktar, TestData.T0, TestData.T0.AddHours(24))).Id;
            uow.Commit();
        }

        using var okuma = _db.Reopen().Begin(UnitOfWorkMode.Read);
        Assert.Equal(miktar, okuma.Donations.GetByItemId(kalemId)!.Items[0].TotalQuantity);
        Assert.Equal(miktar, okuma.NeedRequests.GetById(talepId)!.RequestedQuantity);
        Assert.Equal(miktar, okuma.Allocations.GetById(tahsisId)!.Quantity);
        Assert.Equal(miktar.ToString(CultureInfo.InvariantCulture), _db.Scalar<string>($"SELECT Quantity FROM Allocations WHERE Id = {tahsisId};"));
        Assert.Equal("text", _db.Scalar<string>($"SELECT typeof(Quantity) FROM Allocations WHERE Id = {tahsisId};"));
    }

    [Fact]
    public void Decimal_CalismaKulturundenBagimsizdir_TrTRVirgulluKulturdeDeAyniMetinYazilir()
    {
        var onceki = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var uow = _db.Store.Begin(UnitOfWorkMode.Write);
            var bagis = new Donation(1, TestData.T0);
            var kalem = TestData.NewItem();
            kalem.Unit = Unit.Kg;
            kalem.TotalQuantity = 2.75m;
            bagis.AddItem(kalem);
            var eklenen = uow.Donations.Add(bagis);
            uow.Commit();

            Assert.Equal(2.75m, eklenen.Items[0].TotalQuantity);
        }
        finally
        {
            CultureInfo.CurrentCulture = onceki;
        }

        Assert.Equal("2.75", _db.Scalar<string>("SELECT TotalQuantity FROM DonationItems;"));
    }

    [Fact]
    public void Utc_TickHassasiyetindeVeKindUtcOlarakGeriOkunur_SozlukSirasiZamanSirasidir()
    {
        var zamanlar = new[]
        {
            TestData.T0.AddTicks(1),
            TestData.T0.AddTicks(1234567),
            new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc).AddTicks(9999999)
        };

        int teslimatId;
        using (var uow = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            var bagis = new Donation(1, zamanlar[0]);
            var kalem = TestData.NewItem();
            kalem.ExpiryAt = zamanlar[2];
            kalem.DeliveryDeadline = zamanlar[1];
            bagis.AddItem(kalem);
            var kalemId = uow.Donations.Add(bagis).Items[0].Id;
            var talepId = uow.NeedRequests.Add(TestData.NewNeed()).Id;
            var tahsisId = uow.Allocations.Add(new Allocation(kalemId, talepId, 5m, zamanlar[0], zamanlar[1])).Id;
            var teslimat = new Delivery(tahsisId);
            teslimat.AssignVolunteer(3, zamanlar[0]);
            teslimat.RecordPickUp(zamanlar[1]);
            teslimatId = uow.Deliveries.Add(teslimat).Id;
            uow.Commit();
        }

        using var okuma = _db.Reopen().Begin(UnitOfWorkMode.Read);
        var bagisGeri = okuma.Donations.GetAll().Single();
        var teslimatGeri = okuma.Deliveries.GetAll().Single(d => d.Id == teslimatId);
        Assert.Equal(zamanlar[0], bagisGeri.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, bagisGeri.CreatedAt.Kind);
        Assert.Equal(zamanlar[2], bagisGeri.Items[0].ExpiryAt);
        Assert.Equal(zamanlar[1], bagisGeri.Items[0].DeliveryDeadline);
        Assert.Equal((zamanlar[0], zamanlar[1]), (teslimatGeri.AssignedAt!.Value, teslimatGeri.PickedUpAt!.Value));
        Assert.All(new[] { teslimatGeri.AssignedAt.Value, teslimatGeri.PickedUpAt.Value }, z => Assert.Equal(DateTimeKind.Utc, z.Kind));
        Assert.Equal(1L, _db.Scalar<long>("SELECT COUNT(*) FROM Allocations WHERE ReservedUntil > CreatedAt;"));
    }

    // ---------- Kalıcılık: yeniden açınca aynı (AT-15) ----------

    [Fact]
    public void Kalicilik_ButunVarlikTurleriVeDurumlar_YenidenAcinincaAyniDegerlerleGeriYuklenir()
    {
        Donation bagis;
        NeedRequest talep;
        Allocation tahsis;
        Delivery teslimat;
        AuditEvent olay;
        using (var uow = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            bagis = uow.Donations.Add(TestData.NewDonation(1, 3));
            talep = uow.NeedRequests.Add(TestData.NewNeed());
            tahsis = uow.Allocations.Add(new Allocation(bagis.Items[1].Id, talep.Id, 7.5m, TestData.T0, TestData.T0.AddHours(24)));

            foreach (var gecis in new Action[] { tahsis.Accept, tahsis.Assign, tahsis.MarkPickedUp, tahsis.MarkDroppedOff, tahsis.Confirm })
            {
                var beklenen = tahsis.Status;
                gecis();
                Assert.True(uow.Allocations.TryUpdate(tahsis, beklenen));
            }

            teslimat = uow.Deliveries.Add(TestData.NewDeliveryAtStage(4, 0, tahsis.Id, volunteerId: 3));
            talep.Close();
            uow.NeedRequests.Update(talep);
            var yonetici = uow.Users.GetById(2)!;
            yonetici.Deactivate();
            uow.Users.Update(yonetici);
            olay = uow.AuditEvents.Add(new AuditEvent("Allocation", tahsis.Id, "Confirm", 2, TestData.T0, "Teslim onaylandı."));
            uow.Commit();
        }

        var yeniden = _db.Reopen();
        using var okuma = yeniden.Begin(UnitOfWorkMode.Read);
        EntityAssert.Equivalent(bagis, okuma.Donations.GetById(bagis.Id));
        EntityAssert.Equivalent(talep, okuma.NeedRequests.GetById(talep.Id));
        EntityAssert.Equivalent(tahsis, okuma.Allocations.GetById(tahsis.Id));
        EntityAssert.Equivalent(teslimat, okuma.Deliveries.GetByAllocationId(tahsis.Id));
        EntityAssert.Equivalent(olay, okuma.AuditEvents.GetAll().Single());
        Assert.Equal(AllocationStatus.Delivered, okuma.Allocations.GetById(tahsis.Id)!.Status);
        Assert.Equal(NeedRequestStatus.Closed, okuma.NeedRequests.GetById(talep.Id)!.Status);
        Assert.False(okuma.Users.GetById(2)!.IsActive);
        Assert.IsType<Recipient>(okuma.Users.GetById(2));
        Assert.Equal(new FoodCycle.Entities.ValueObjects.Location(-3.25, 0.1), ((Recipient)okuma.Users.GetById(2)!).Location);
    }

    [Theory]
    [InlineData(AllocationStatus.Proposed)]
    [InlineData(AllocationStatus.Accepted)]
    [InlineData(AllocationStatus.Assigned)]
    [InlineData(AllocationStatus.PickedUp)]
    [InlineData(AllocationStatus.AwaitingConfirmation)]
    [InlineData(AllocationStatus.Delivered)]
    [InlineData(AllocationStatus.Rejected)]
    [InlineData(AllocationStatus.Cancelled)]
    [InlineData(AllocationStatus.Expired)]
    [InlineData(AllocationStatus.DeliveryFailed)]
    public void Kalicilik_HerTahsisDurumuSaklanirVeYenidenKurulur(AllocationStatus durum)
    {
        int id;
        using (var uow = _db.Store.Begin(UnitOfWorkMode.Write))
        {
            var kalemId = uow.Donations.Add(TestData.NewDonation(1, 1)).Items[0].Id;
            var talepId = uow.NeedRequests.Add(TestData.NewNeed()).Id;
            var tahsis = uow.Allocations.Add(new Allocation(kalemId, talepId, 5m, TestData.T0, TestData.T0.AddHours(24)));
            var hedef = TestData.NewAllocationIn(durum, tahsis.Id, kalemId, talepId, 5m);
            Assert.True(uow.Allocations.TryUpdate(hedef, AllocationStatus.Proposed));
            id = tahsis.Id;
            uow.Commit();
        }

        using var okuma = _db.Reopen().Begin(UnitOfWorkMode.Read);
        var geri = okuma.Allocations.GetById(id)!;
        Assert.Equal(durum, geri.Status);
        Assert.Equal(durum.ToString(), _db.Scalar<string>($"SELECT Status FROM Allocations WHERE Id = {id};"));
    }

    // ---------- E-posta (P-14) ----------

    [Theory]
    [InlineData("yonetici4@example.com")]
    [InlineData("YONETICI4@EXAMPLE.COM")]
    [InlineData("Yonetici4@Example.Com")]
    public void Eposta_AsciiHarflerdeBuyukKucukDuyarsiz_TrTRKulturundeDe(string aranan)
    {
        var onceki = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var uow = _db.Store.Begin(UnitOfWorkMode.Read);

            var bulunan = uow.Users.GetByEmail(aranan);

            Assert.Equal(4, bulunan!.Id);
            Assert.Equal("yonetici4@example.com", bulunan.Email);
        }
        finally
        {
            CultureInfo.CurrentCulture = onceki;
        }
    }

    [Theory]
    [InlineData("çöl.göğüş@örnek.com", "ÇÖL.GÖĞÜŞ@ÖRNEK.COM")]
    [InlineData("şule.ün@örnek.com", "ŞULE.ÜN@ÖRNEK.COM")]
    [InlineData("ÇÖL.GÖĞÜŞ@ÖRNEK.COM", "çöl.göğüş@örnek.com")]
    public void Eposta_AsciiDisiHarflerdeDeBuyukKucukDuyarsiz_NocaseSiniriAsilir(string saklanan, string aranan)
    {
        _db.Store.SeedUsersIfMissing([new Admin(20, "Yönetici", saklanan, "hash")]);
        var onceki = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var uow = _db.Store.Begin(UnitOfWorkMode.Read);

            var bulunan = uow.Users.GetByEmail(aranan);

            Assert.Equal(20, bulunan!.Id);
            Assert.Equal(saklanan, bulunan.Email);   // saklandığı yazımla döner
        }
        finally
        {
            CultureInfo.CurrentCulture = onceki;
        }
    }

    [Fact]
    public void Eposta_NoktasizIIleNoktaliI_AyriAdreslerdir_DegismezKulturSiniri()
    {
        // Değişmez kültürde "I" küçük harfte "i" olur, "ı" olmaz: "ışık@" ve "IŞIK@" farklı anahtarlardır. Türkçe kültüre göre eşleştirme
        // yapılmaz (P-14: çalışma kültüründen bağımsız). Bu bilinen sınırdır.
        _db.Store.SeedUsersIfMissing([new Admin(21, "Yönetici", "ışık@örnek.com", "hash")]);
        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);

        Assert.Equal(21, uow.Users.GetByEmail("ışık@örnek.com")!.Id);
        Assert.Null(uow.Users.GetByEmail("IŞIK@ÖRNEK.COM"));
    }

    [Fact]
    public void Eposta_NoktaliBuyukI_DegismezKulturdeKuculmez_YalnizcaKendisiyleEslesir_iIleEslesmez()
    {
        // .NET değişmez kültürü U+0130 (İ) harfini küçültmez: "İNCE" ve "İnce" aynı anahtarı (İnce) verir, "ince" farklıdır.
        _db.Store.SeedUsersIfMissing([new Admin(22, "Yönetici", "İNCE@ÖRNEK.COM", "hash")]);
        var onceki = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var uow = _db.Store.Begin(UnitOfWorkMode.Read);

            Assert.Equal(22, uow.Users.GetByEmail("İnce@örnek.com")!.Id);
            Assert.Equal(22, uow.Users.GetByEmail("İNCE@ÖRNEK.COM")!.Id);
            Assert.Null(uow.Users.GetByEmail("ince@örnek.com"));
            Assert.Null(uow.Users.GetByEmail("INCE@ÖRNEK.COM"));
        }
        finally
        {
            CultureInfo.CurrentCulture = onceki;
        }
    }

    [Fact]
    public void Eposta_TurkceIHarfleri_FarkliAnahtarlarOldugundanAyriHesapOlarakEklenebilir_BilinenSinir()
    {
        // Değişmez kültür ile Türkçe dil kuralı farklıdır: Türkçede aynı sayılabilecek "İNCE" ile "ince" burada iki ayrı adrestir.
        // Hesap kimliği politikası değiştirilmemiştir (DD-46, açık karar).
        var eklenen = _db.Store.SeedUsersIfMissing([new Admin(23, "A", "İNCE@örnek.com", "h"), new Admin(24, "B", "ince@örnek.com", "h")]);

        Assert.Equal(2, eklenen);
    }

    [Fact]
    public void Eposta_YalnizcaBuyukKucukHarfteFarkliIkinciHesapAcilamaz_EklemeAtlanir_HamEklemeBenzersizlikleReddedilir()
    {
        var eklenen = _db.Store.SeedUsersIfMissing([new Admin(30, "Yönetici", "YONETICI4@EXAMPLE.COM", "hash")]);

        Assert.Equal(0, eklenen);
        Assert.Equal(4L, _db.Scalar<long>("SELECT COUNT(*) FROM Users;"));
        var hata = Assert.Throws<Microsoft.Data.Sqlite.SqliteException>(() => _db.Execute(
            "INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive) VALUES (31, 'Admin', 'X', 'YONETICI4@example.com', 'yonetici4@example.com', 'h', 1);"));
        Assert.Equal(19, hata.SqliteErrorCode);
    }

    // ---------- Bozuk satırlar ve EntityRebuilder ----------

    public static TheoryData<string, string, string> BozukSatirlar() => new()
    {
        { "tanımsız tahsis durumu", "UPDATE Allocations SET Status = 'Lost' WHERE Id = 1;", "Allocations" },
        { "sayısal tahsis durumu", "UPDATE Allocations SET Status = '3' WHERE Id = 1;", "Allocations" },
        { "küçük harfli tahsis durumu", "UPDATE Allocations SET Status = 'proposed' WHERE Id = 1;", "Allocations" },
        { "sıfır tahsis miktarı", "UPDATE Allocations SET Quantity = '0' WHERE Id = 1;", "Allocations" },
        { "negatif tahsis miktarı", "UPDATE Allocations SET Quantity = '-5' WHERE Id = 1;", "Allocations" },
        { "UTC olmayan zaman", "UPDATE Allocations SET CreatedAt = '2026-12-09T12:00:00.0000000+03:00' WHERE Id = 1;", "Allocations" },
        { "tanımsız rol", "UPDATE Users SET Role = 'Root' WHERE Id = 3;", "Users" },
        { "kurumsuz bağışçı", "UPDATE Users SET OrganizationName = NULL WHERE Id = 1;", "Users" },
        { "aktiflik 2", "UPDATE Users SET IsActive = 2 WHERE Id = 3;", "Users" },
        { "atamasız teslim alma", "UPDATE Deliveries SET VolunteerId = NULL, AssignedAt = NULL WHERE Id = 1;", "Deliveries" },
        { "tanımsız talep durumu", "UPDATE NeedRequests SET Status = 'Paused' WHERE Id = 1;", "NeedRequests" },
        { "tanımsız kategori", "UPDATE DonationItems SET Category = 'Meat' WHERE Id = 1;", "Donations" },
        { "boş denetim açıklaması", "DROP TRIGGER TR_AuditEvents_NoUpdate; UPDATE AuditEvents SET Description = '   ' WHERE Id = 1;", "AuditEvents" }
    };

    [Theory]
    [MemberData(nameof(BozukSatirlar))]
    public void BozukSatir_VeriTabaniKisitlariAtlanmissaBile_OkumadaRebuildExceptionIleReddedilir_SessizceDonusturulmez(string ad, string sql, string tablo)
    {
        Assert.False(string.IsNullOrEmpty(ad));
        SeedTamZincir();
        _db.Execute(sql, foreignKeys: false, ignoreCheckConstraints: true);

        using var uow = _db.Store.Begin(UnitOfWorkMode.Read);
        Action okuma = tablo switch
        {
            "Allocations" => () => uow.Allocations.GetAll(),
            "Users" => () => uow.Users.GetAll(),
            "Deliveries" => () => uow.Deliveries.GetAll(),
            "NeedRequests" => () => uow.NeedRequests.GetAll(),
            "Donations" => () => uow.Donations.GetAll(),
            _ => () => uow.AuditEvents.GetAll()
        };

        Assert.Throws<RebuildException>(okuma);
    }

    [Fact]
    public void BozukIliski_EksikYabanciAnahtar_ForeignKeyCheckIleTespitEdilir_IsKatmaniVeriButunluguHatasiVerir()
    {
        SeedTamZincir();
        _db.Execute("UPDATE Allocations SET DonationItemId = 999 WHERE Id = 1;", foreignKeys: false);

        Assert.True(_db.Scalar<long>("SELECT COUNT(*) FROM pragma_foreign_key_check;") > 0);
        var sure = new ExpirationService(_db.Store);
        Assert.Throws<InvalidOperationException>(() => sure.ExpireOverdueAllocations(4, TestData.T0.AddDays(5)));
        Assert.Equal("Proposed", _db.Scalar<string>("SELECT Status FROM Allocations WHERE Id = 1;"));
    }

    [Fact]
    public void BozukParolaOzeti_GirisGuvenliBicimdeReddedilir_IstisnaYok()
    {
        _db.Store.SeedUsersIfMissing([new Admin(40, "Yönetici", "bozuk@example.com", "bozuk-ozet-bicimi")]);
        var giris = new AuthenticationService(_db.Store, new PasswordHasher());

        var sonuc = giris.Login("bozuk@example.com", "herhangi-bir-parola");

        Assert.Equal(BusinessErrorCode.InvalidCredentials, sonuc.Error!.Code);
    }

    // ---------- Yardımcılar ----------

    /// <summary>Bağış (kalem 1), talep (1), Proposed tahsis (1), teslim alınmış teslimat (1) ve bir denetim olayı.</summary>
    private void SeedTamZincir()
    {
        using var uow = _db.Store.Begin(UnitOfWorkMode.Write);
        uow.Donations.Add(TestData.NewDonation(1, 1));
        uow.NeedRequests.Add(TestData.NewNeed());
        uow.Allocations.Add(new Allocation(1, 1, 5m, TestData.T0, TestData.T0.AddHours(24)));
        uow.Deliveries.Add(TestData.NewDeliveryAtStage(2, 0, 1, volunteerId: 3));
        uow.AuditEvents.Add(new AuditEvent("Allocation", 1, "Propose", 4, TestData.T0, "Öneri."));
        uow.Commit();
    }
}
