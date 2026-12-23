using System.Reflection;
using FoodCycle.Business.Auditing;
using FoodCycle.Entities.Users;
using FoodCycle.Tests.Support;
using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Business.Auditing;

/// <summary>DD-38, DD-41, DD-43: olay nesnesi üretimi; fabrika depoya yazmaz, saat okumaz, Entities'i değiştirmez.</summary>
public class AuditEventFactoryTests
{
    private static readonly DateTime Simdi = TestData.T0.AddHours(5);

    public static TheoryData<string> Eylemler()
    {
        var veri = new TheoryData<string>();
        foreach (var eylem in AuditActions.All)
        {
            veri.Add(eylem);
        }

        return veri;
    }

    public static TheoryData<string> Turler()
    {
        var veri = new TheoryData<string>();
        foreach (var tur in AuditEntityTypes.All)
        {
            veri.Add(tur);
        }

        return veri;
    }

    public static TheoryData<UserRole> Roller()
    {
        var veri = new TheoryData<UserRole>();
        foreach (var rol in Enum.GetValues<UserRole>())
        {
            veri.Add(rol);
        }

        return veri;
    }

    // ---------- Create: başarılı üretim ----------

    [Theory]
    [MemberData(nameof(Eylemler))]
    public void Create_15EylemınHepsiKabulEdilir_AlanlarEslesir(string eylem)
    {
        var olay = AuditEventFactory.Create(AuditEntityTypes.Allocation, 17, eylem, 4, Simdi, "Açıklama.");

        Assert.Equal(eylem, olay.Action);
        Assert.Equal("Allocation", olay.EntityType);
        Assert.Equal(17, olay.EntityId);
        Assert.Equal(4, olay.ActorId);
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Equal(DateTimeKind.Utc, olay.Timestamp.Kind);
        Assert.Equal("Açıklama.", olay.Description);
        Assert.Equal(0, olay.Id); // kaydedilmemiş; kimlik depo tarafından verilir
    }

    [Theory]
    [MemberData(nameof(Turler))]
    public void Create_5VarlikTuruninHepsiKabulEdilir(string tur)
    {
        var olay = AuditEventFactory.Create(tur, 1, AuditActions.Create, 2, Simdi, "Oluşturuldu.");

        Assert.Equal(tur, olay.EntityType);
    }

    [Fact]
    public void Create_AciklamayiKirpmadanVeDegistirmedenSaklar()
    {
        var olay = AuditEventFactory.Create(AuditEntityTypes.Donation, 1, AuditActions.Create, 2, Simdi, "  Boşluklu  açıklama \n");

        Assert.Equal("  Boşluklu  açıklama \n", olay.Description);
    }

    // ---------- Create: bilinmeyen eylem ve varlık türü ----------

    [Theory]
    [InlineData("create")]
    [InlineData("CREATE")]
    [InlineData("Login")]
    [InlineData("Delete")]
    [InlineData("Create ")]
    [InlineData("Activate,Deactivate")]
    public void Create_BilinmeyenEylem_ArgumentException(string eylem)
    {
        var hata = Assert.Throws<ArgumentException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, eylem, 2, Simdi, "Açıklama."));

        Assert.Equal("action", hata.ParamName);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("Users")]
    [InlineData("DonationItem")]
    [InlineData("AuditEvent")]
    [InlineData("User ")]
    public void Create_BilinmeyenVarlikTuru_ArgumentException(string tur)
    {
        var hata = Assert.Throws<ArgumentException>(() =>
            AuditEventFactory.Create(tur, 1, AuditActions.Create, 2, Simdi, "Açıklama."));

        Assert.Equal("entityType", hata.ParamName);
    }

    [Fact]
    public void Create_NullVeBosEylemVeTur_Reddedilir()
    {
        Assert.ThrowsAny<ArgumentException>(() => AuditEventFactory.Create(null!, 1, AuditActions.Create, 2, Simdi, "A."));
        Assert.ThrowsAny<ArgumentException>(() => AuditEventFactory.Create("", 1, AuditActions.Create, 2, Simdi, "A."));
        Assert.ThrowsAny<ArgumentException>(() => AuditEventFactory.Create(" ", 1, AuditActions.Create, 2, Simdi, "A."));
        Assert.ThrowsAny<ArgumentException>(() => AuditEventFactory.Create(AuditEntityTypes.User, 1, null!, 2, Simdi, "A."));
        Assert.ThrowsAny<ArgumentException>(() => AuditEventFactory.Create(AuditEntityTypes.User, 1, "", 2, Simdi, "A."));
        Assert.ThrowsAny<ArgumentException>(() => AuditEventFactory.Create(AuditEntityTypes.User, 1, " ", 2, Simdi, "A."));
    }

    // ---------- Create: kimlikler ----------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Create_GecersizEntityId_ArgumentOutOfRangeException(int kimlik)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, kimlik, AuditActions.Activate, 2, Simdi, "A."));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Create_GecersizActorId_ArgumentOutOfRangeException(int kimlik)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, kimlik, Simdi, "A."));
    }

    [Fact]
    public void Create_EnBuyukKimlikler_Kabul()
    {
        var olay = AuditEventFactory.Create(AuditEntityTypes.User, int.MaxValue, AuditActions.Activate, int.MaxValue, Simdi, "A.");

        Assert.Equal(int.MaxValue, olay.EntityId);
        Assert.Equal(int.MaxValue, olay.ActorId);
    }

    // ---------- Create: zaman ----------

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Create_UtcOlmayanZaman_ArgumentException(DateTimeKind tur)
    {
        var hata = Assert.Throws<ArgumentException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, DateTime.SpecifyKind(Simdi, tur), "A."));

        Assert.Equal("nowUtc", hata.ParamName);
    }

    [Fact]
    public void Create_ZamaniDonusturmezVeSaatiKendisiOkumaz()
    {
        var sabit = new DateTime(2020, 1, 2, 3, 4, 5, 678, DateTimeKind.Utc).AddTicks(9);

        var olay = AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, sabit, "A.");

        Assert.Equal(sabit, olay.Timestamp);
        Assert.Equal(sabit.Ticks, olay.Timestamp.Ticks);
    }

    // ---------- Create: açıklama ----------

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void Create_BosVeBoslukAciklama_ArgumentException(string aciklama)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, Simdi, aciklama));
    }

    [Fact]
    public void Create_NullAciklama_Reddedilir()
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, Simdi, null!));
    }

    [Fact]
    public void Create_500KarakterKabul_501Reddedilir()
    {
        Assert.Equal(500, AuditEventFactory.MaxDescriptionLength);

        var tam = AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, Simdi, new string('a', 500));
        Assert.Equal(500, tam.Description.Length);

        Assert.Throws<ArgumentException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, Simdi, new string('a', 501)));
    }

    [Fact]
    public void Create_AsiriUzunAciklamaHatasi_AciklamaMetniniIcermez()
    {
        var gizli = "ParolaOzeti-FCPBKDF2$1$SHA256$600000$" + new string('x', 600);

        var hata = Assert.Throws<ArgumentException>(() =>
            AuditEventFactory.Create(AuditEntityTypes.User, 1, AuditActions.Activate, 2, Simdi, gizli));

        Assert.DoesNotContain("ParolaOzeti", hata.ToString());
        Assert.DoesNotContain("FCPBKDF2", hata.ToString());
    }

    // ---------- ForUserActivation ----------

    [Fact]
    public void ForUserActivation_Activate_AlanlarDogru()
    {
        var olay = AuditEventFactory.ForUserActivation(actorId: 4, targetUserId: 9, UserRole.Recipient, activated: true, Simdi);

        Assert.Equal("User", olay.EntityType);
        Assert.Equal(9, olay.EntityId);
        Assert.Equal("Activate", olay.Action);
        Assert.Equal(4, olay.ActorId);
        Assert.Equal(Simdi, olay.Timestamp);
        Assert.Equal("Hesap etkinleştirildi (rol: Recipient). Önceki durum: pasif; yeni durum: aktif.", olay.Description);
        Assert.Equal(0, olay.Id);
    }

    [Fact]
    public void ForUserActivation_Deactivate_AlanlarDogru()
    {
        var olay = AuditEventFactory.ForUserActivation(actorId: 4, targetUserId: 9, UserRole.Donor, activated: false, Simdi);

        Assert.Equal("User", olay.EntityType);
        Assert.Equal(9, olay.EntityId);
        Assert.Equal("Deactivate", olay.Action);
        Assert.Equal(4, olay.ActorId);
        Assert.Equal("Hesap pasifleştirildi (rol: Donor). Önceki durum: aktif; yeni durum: pasif.", olay.Description);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void ForUserActivation_HerRolIcinSabitSablonUretir(UserRole rol)
    {
        var etkin = AuditEventFactory.ForUserActivation(1, 2, rol, true, Simdi);
        var pasif = AuditEventFactory.ForUserActivation(1, 2, rol, false, Simdi);

        Assert.Equal($"Hesap etkinleştirildi (rol: {rol}). Önceki durum: pasif; yeni durum: aktif.", etkin.Description);
        Assert.Equal($"Hesap pasifleştirildi (rol: {rol}). Önceki durum: aktif; yeni durum: pasif.", pasif.Description);
        Assert.Equal(AuditActions.Activate, etkin.Action);
        Assert.Equal(AuditActions.Deactivate, pasif.Action);
    }

    [Fact]
    public void ForUserActivation_FarkliYoneticiVeHedefKimlikleriKarismaz()
    {
        var a = AuditEventFactory.ForUserActivation(actorId: 4, targetUserId: 9, UserRole.Volunteer, true, Simdi);
        var b = AuditEventFactory.ForUserActivation(actorId: 9, targetUserId: 4, UserRole.Admin, true, Simdi);

        Assert.Equal((4, 9), (a.ActorId, a.EntityId));
        Assert.Equal((9, 4), (b.ActorId, b.EntityId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void ForUserActivation_GecersizKimlikler_ArgumentOutOfRangeException(int kimlik)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditEventFactory.ForUserActivation(kimlik, 2, UserRole.Donor, true, Simdi));
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditEventFactory.ForUserActivation(1, kimlik, UserRole.Donor, true, Simdi));
    }

    [Fact]
    public void ForUserActivation_TanimsizRol_VeUtcOlmayanZaman_Reddedilir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AuditEventFactory.ForUserActivation(1, 2, (UserRole)99, true, Simdi));
        Assert.Throws<ArgumentException>(() =>
            AuditEventFactory.ForUserActivation(1, 2, UserRole.Donor, true, DateTime.SpecifyKind(Simdi, DateTimeKind.Local)));
    }

    // ---------- Hassas veri ----------

    [Fact]
    public void ForUserActivation_ImzasiAdEpostaVeOzetAlmaz()
    {
        var yontem = typeof(AuditEventFactory).GetMethod(nameof(AuditEventFactory.ForUserActivation))!;
        var tipler = yontem.GetParameters().Select(p => p.ParameterType).ToArray();

        Assert.Equal([typeof(int), typeof(int), typeof(UserRole), typeof(bool), typeof(DateTime)], tipler);
        Assert.DoesNotContain(typeof(string), tipler);
        Assert.DoesNotContain(typeof(User), tipler);
    }

    [Theory]
    [MemberData(nameof(Roller))]
    public void ForUserActivation_Aciklama_KullaniciAdiEpostaVeOzetiIcermez(UserRole rol)
    {
        var hedef = TestData.NewUser(rol, 9, isActive: true);

        foreach (var etkin in new[] { true, false })
        {
            var olay = AuditEventFactory.ForUserActivation(4, hedef.Id, hedef.Role, etkin, Simdi);

            Assert.DoesNotContain(hedef.Name, olay.Description);
            Assert.DoesNotContain(hedef.Email, olay.Description);
            Assert.DoesNotContain(hedef.PasswordHash, olay.Description);
            Assert.DoesNotContain("@", olay.Description);
            Assert.DoesNotContain("hash", olay.Description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("parola", olay.Description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("FCPBKDF2", olay.Description);
        }
    }

    // ---------- Yan etki yok ----------

    [Fact]
    public void Fabrika_EntitiesNesneleriniDegistirmez()
    {
        var hedef = TestData.NewRecipient(9, isActive: false);
        var yonetici = TestData.NewAdmin(4);

        _ = AuditEventFactory.ForUserActivation(yonetici.Id, hedef.Id, hedef.Role, activated: true, Simdi);

        Assert.False(hedef.IsActive);
        Assert.True(yonetici.IsActive);
        Assert.Equal("hash-alici", hedef.PasswordHash);
    }

    [Fact]
    public void Fabrika_OlayUretirkenDepoyaYazmaz()
    {
        var depo = new InMemoryStore();
        depo.SeedUsers(TestData.NewAdmin(4), TestData.NewRecipient(9));
        var fabrika = new InMemoryUnitOfWorkFactory(depo);
        var onceki = depo.Snapshot();

        var olay = AuditEventFactory.ForUserActivation(4, 9, UserRole.Recipient, true, Simdi);
        _ = AuditEventFactory.Create(AuditEntityTypes.Donation, 1, AuditActions.Create, 4, Simdi, "Bağış oluşturuldu.");

        Assert.Equal(0, olay.Id);
        Assert.Equal(0, depo.CommitCount);
        Assert.Empty(depo.Snapshot().AuditEvents);
        Assert.Equal(onceki.Users.Count, depo.Snapshot().Users.Count);
        using var okuma = fabrika.Begin(FoodCycle.DataAccess.Abstractions.UnitOfWorkMode.Read);
        Assert.Empty(okuma.AuditEvents.GetAll());
    }

    [Fact]
    public void Fabrika_StatikVeDurumsuzdur_SaatVeDepoBagimliligiYoktur()
    {
        var tip = typeof(AuditEventFactory);

        Assert.True(tip.IsAbstract && tip.IsSealed);
        var durumAlanlari = tip.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(f => !f.IsLiteral).ToArray();
        Assert.Empty(durumAlanlari);
        Assert.DoesNotContain(
            tip.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .SelectMany(m => m.GetParameters()).Select(p => p.ParameterType),
            t => t == typeof(TimeProvider) || t.Name.Contains("UnitOfWork", StringComparison.Ordinal) || t.Name.Contains("Repository", StringComparison.Ordinal));
    }
}
