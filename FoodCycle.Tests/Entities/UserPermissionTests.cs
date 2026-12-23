using FoodCycle.Entities.Users;
using FoodCycle.Entities.ValueObjects;

namespace FoodCycle.Tests.Entities;

/// <summary>Rol–izin matrisi (DESIGN_DECISIONS DD-09) ve aktiflik denetimi.</summary>
public class UserPermissionTests
{
    // DD-09 tablosundan aynen alınmıştır; ViewStatistics "Tümü" satırıdır.
    private static readonly IReadOnlyDictionary<UserRole, Permission[]> Beklenen =
        new Dictionary<UserRole, Permission[]>
        {
            [UserRole.Donor] =
            [
                Permission.CreateDonation,
                Permission.ViewOwnDonations,
                Permission.ViewStatistics
            ],
            [UserRole.Recipient] =
            [
                Permission.CreateNeedRequest,
                Permission.ViewOwnNeedRequests,
                Permission.AcceptProposal,
                Permission.RejectProposal,
                Permission.ConfirmDelivery,
                Permission.ViewStatistics
            ],
            [UserRole.Volunteer] =
            [
                Permission.ClaimDeliveryTask,
                Permission.ReportPickedUp,
                Permission.ReportDroppedOff,
                Permission.ViewStatistics
            ],
            [UserRole.Admin] =
            [
                Permission.ManageUsers,
                Permission.ViewAllRecords,
                Permission.RunMatching,
                Permission.CancelAllocation,
                Permission.CloseFailedDelivery,
                Permission.ViewStatistics
            ]
        };

    private static User Olustur(UserRole rol, bool isActive = true) => rol switch
    {
        UserRole.Donor => new Donor(1, "Fırın", "firin@example.com", "ozet", "Merkez Fırın", "Adres 1", new Location(0, 0), isActive),
        UserRole.Recipient => new Recipient(2, "Aşevi", "asevi@example.com", "ozet", "Merkez Aşevi", "Adres 2", new Location(3, 4), isActive),
        UserRole.Volunteer => new Volunteer(3, "Gönüllü", "gonullu@example.com", "ozet", isActive),
        UserRole.Admin => new Admin(4, "Yönetici", "yonetici@example.com", "ozet", isActive),
        _ => throw new ArgumentOutOfRangeException(nameof(rol))
    };

    public static TheoryData<UserRole, Permission, bool> TumKombinasyonlar()
    {
        var veri = new TheoryData<UserRole, Permission, bool>();
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            foreach (Permission izin in Enum.GetValues<Permission>())
            {
                veri.Add(rol, izin, Beklenen[rol].Contains(izin));
            }
        }

        return veri;
    }

    public static TheoryData<UserRole, Permission> TumKombinasyonlarIzinsiz()
    {
        var veri = new TheoryData<UserRole, Permission>();
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            foreach (Permission izin in Enum.GetValues<Permission>())
            {
                veri.Add(rol, izin);
            }
        }

        return veri;
    }

    // --- Matris: 4 rol x 16 izin ---

    [Theory]
    [MemberData(nameof(TumKombinasyonlar))]
    public void CanPerform_AktifKullanicidaMatrisleAyniSonucuVerir(UserRole rol, Permission izin, bool beklenen)
    {
        Assert.Equal(beklenen, Olustur(rol).CanPerform(izin));
    }

    [Theory]
    [InlineData(UserRole.Donor)]
    [InlineData(UserRole.Recipient)]
    [InlineData(UserRole.Volunteer)]
    [InlineData(UserRole.Admin)]
    public void Her_Rol_YalnizcaKendiIzinlerineSahiptir(UserRole rol)
    {
        User kullanici = Olustur(rol);

        Permission[] verilenler = Enum.GetValues<Permission>().Where(kullanici.CanPerform).ToArray();

        Assert.Equal(Beklenen[rol].OrderBy(p => p), verilenler.OrderBy(p => p));
    }

    [Fact]
    public void Donor_KendiIslemleriniYapabilir()
    {
        var donor = Olustur(UserRole.Donor);

        Assert.True(donor.CanPerform(Permission.CreateDonation));
        Assert.True(donor.CanPerform(Permission.ViewOwnDonations));
    }

    [Fact]
    public void Donor_DigerRollerinIslemleriniYapamaz()
    {
        var donor = Olustur(UserRole.Donor);

        Assert.False(donor.CanPerform(Permission.AcceptProposal));
        Assert.False(donor.CanPerform(Permission.ConfirmDelivery));
        Assert.False(donor.CanPerform(Permission.ClaimDeliveryTask));
        Assert.False(donor.CanPerform(Permission.RunMatching));
    }

    [Fact]
    public void Recipient_KendiIslemleriniYapabilir()
    {
        var alici = Olustur(UserRole.Recipient);

        Assert.True(alici.CanPerform(Permission.CreateNeedRequest));
        Assert.True(alici.CanPerform(Permission.ViewOwnNeedRequests));
        Assert.True(alici.CanPerform(Permission.AcceptProposal));
        Assert.True(alici.CanPerform(Permission.RejectProposal));
        Assert.True(alici.CanPerform(Permission.ConfirmDelivery));
    }

    [Fact]
    public void Recipient_DigerRollerinIslemleriniYapamaz()
    {
        var alici = Olustur(UserRole.Recipient);

        Assert.False(alici.CanPerform(Permission.CreateDonation));
        Assert.False(alici.CanPerform(Permission.ClaimDeliveryTask));
        Assert.False(alici.CanPerform(Permission.ManageUsers));
        Assert.False(alici.CanPerform(Permission.CancelAllocation));
    }

    [Fact]
    public void Volunteer_KendiIslemleriniYapabilir()
    {
        var gonullu = Olustur(UserRole.Volunteer);

        Assert.True(gonullu.CanPerform(Permission.ClaimDeliveryTask));
        Assert.True(gonullu.CanPerform(Permission.ReportPickedUp));
        Assert.True(gonullu.CanPerform(Permission.ReportDroppedOff));
    }

    [Fact]
    public void Volunteer_DigerRollerinIslemleriniYapamaz()
    {
        var gonullu = Olustur(UserRole.Volunteer);

        Assert.False(gonullu.CanPerform(Permission.ConfirmDelivery));
        Assert.False(gonullu.CanPerform(Permission.CreateDonation));
        Assert.False(gonullu.CanPerform(Permission.RunMatching));
    }

    [Fact]
    public void ViewStatistics_ButunRollereVerilir()
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.True(Olustur(rol).CanPerform(Permission.ViewStatistics), $"{rol} ViewStatistics iznine sahip olmalıdır.");
        }
    }

    [Fact]
    public void Matris_ViewStatisticsHaricHerIzinTekRoleAittir()
    {
        foreach (Permission izin in Enum.GetValues<Permission>().Where(p => p != Permission.ViewStatistics))
        {
            int sahipSayisi = Enum.GetValues<UserRole>().Count(rol => Olustur(rol).CanPerform(izin));

            Assert.Equal(1, sahipSayisi);
        }
    }

    [Fact]
    public void Matris_HerIzinEnAzBirRoleVerilmistir()
    {
        foreach (Permission izin in Enum.GetValues<Permission>())
        {
            Assert.Contains(Enum.GetValues<UserRole>(), rol => Olustur(rol).CanPerform(izin));
        }
    }

    [Fact]
    public void Permission_OnAltiDegerdirYeniIzinSondadirVeMevcutDegerlerKorunur()
    {
        Permission[] mevcutOnBes =
        [
            Permission.CreateDonation, Permission.ViewOwnDonations, Permission.CreateNeedRequest, Permission.ViewOwnNeedRequests,
            Permission.AcceptProposal, Permission.RejectProposal, Permission.ConfirmDelivery, Permission.ClaimDeliveryTask,
            Permission.ReportPickedUp, Permission.ReportDroppedOff, Permission.ManageUsers, Permission.ViewAllRecords,
            Permission.ViewStatistics, Permission.RunMatching, Permission.CancelAllocation
        ];

        Assert.Equal(16, Enum.GetValues<Permission>().Length);
        Assert.Equal(Enumerable.Range(0, 15), mevcutOnBes.Select(p => (int)p));
        Assert.Equal(15, (int)Permission.CloseFailedDelivery);
    }

    [Fact]
    public void Tanimsiz_IzinDegeri_Reddedilir()
    {
        foreach (UserRole rol in Enum.GetValues<UserRole>())
        {
            Assert.False(Olustur(rol).CanPerform((Permission)999));
        }
    }

    // --- Admin sınırsız yetkili değildir ---

    [Fact]
    public void Admin_ButunIzinlereSahipDegildir()
    {
        var admin = Olustur(UserRole.Admin);

        int sahipOlunan = Enum.GetValues<Permission>().Count(admin.CanPerform);

        Assert.Equal(6, sahipOlunan);
        Assert.True(sahipOlunan < Enum.GetValues<Permission>().Length);
    }

    [Fact]
    public void Admin_TanimliIzinlerineSahiptir()
    {
        var admin = Olustur(UserRole.Admin);

        Assert.True(admin.CanPerform(Permission.ManageUsers));
        Assert.True(admin.CanPerform(Permission.ViewAllRecords));
        Assert.True(admin.CanPerform(Permission.RunMatching));
        Assert.True(admin.CanPerform(Permission.CancelAllocation));
        Assert.True(admin.CanPerform(Permission.CloseFailedDelivery));
        Assert.True(admin.CanPerform(Permission.ViewStatistics));
    }

    [Theory]
    [InlineData(UserRole.Admin, true)]
    [InlineData(UserRole.Donor, false)]
    [InlineData(UserRole.Recipient, false)]
    [InlineData(UserRole.Volunteer, false)]
    public void CloseFailedDelivery_YalnizcaAdmineVerilir(UserRole rol, bool beklenen)
    {
        Assert.Equal(beklenen, Olustur(rol).CanPerform(Permission.CloseFailedDelivery));
    }

    [Fact]
    public void CloseFailedDelivery_PasifAdminKullanamaz_VeKurumOnayiIzniVermez()
    {
        var pasifAdmin = new Admin(4, "Yönetici", "yonetici@example.com", "ozet", isActive: false);

        Assert.False(pasifAdmin.CanPerform(Permission.CloseFailedDelivery));
        Assert.False(Olustur(UserRole.Admin).CanPerform(Permission.ConfirmDelivery));
    }

    [Theory]
    [InlineData(Permission.AcceptProposal)]
    [InlineData(Permission.RejectProposal)]
    [InlineData(Permission.ConfirmDelivery)]
    public void Admin_KurumAdinaKabulRetVeTeslimOnayiYapamaz(Permission izin)
    {
        Assert.False(Olustur(UserRole.Admin).CanPerform(izin));
    }

    [Theory]
    [InlineData(Permission.CreateNeedRequest)]
    [InlineData(Permission.ViewOwnNeedRequests)]
    [InlineData(Permission.AcceptProposal)]
    [InlineData(Permission.RejectProposal)]
    [InlineData(Permission.ConfirmDelivery)]
    public void Admin_RecipientaOzguIslemlerinHicbiriniYapamaz(Permission izin)
    {
        Assert.False(Olustur(UserRole.Admin).CanPerform(izin));
        Assert.True(Olustur(UserRole.Recipient).CanPerform(izin));
    }

    [Theory]
    [InlineData(Permission.CreateDonation)]
    [InlineData(Permission.ViewOwnDonations)]
    [InlineData(Permission.ClaimDeliveryTask)]
    [InlineData(Permission.ReportPickedUp)]
    [InlineData(Permission.ReportDroppedOff)]
    public void Admin_DonorVeVolunteerIslemlerineSahipDegildir(Permission izin)
    {
        Assert.False(Olustur(UserRole.Admin).CanPerform(izin));
    }

    // --- Pasif kullanıcı ---

    [Theory]
    [MemberData(nameof(TumKombinasyonlarIzinsiz))]
    public void CanPerform_PasifKullanici_HicbirIzneSahipDegildir(UserRole rol, Permission izin)
    {
        Assert.False(Olustur(rol, isActive: false).CanPerform(izin));
    }

    [Theory]
    [MemberData(nameof(TumKombinasyonlar))]
    public void CanPerform_AktiftenPasifeGecince_IzinleriKaybeder(UserRole rol, Permission izin, bool beklenenAktifSonuc)
    {
        User kullanici = Olustur(rol);
        Assert.Equal(beklenenAktifSonuc, kullanici.CanPerform(izin));

        kullanici.Deactivate();

        Assert.False(kullanici.CanPerform(izin));
    }

    [Theory]
    [MemberData(nameof(TumKombinasyonlar))]
    public void CanPerform_PasiftenAktifeGecince_RolIzinleriGeriGelir(UserRole rol, Permission izin, bool beklenen)
    {
        User kullanici = Olustur(rol, isActive: false);
        Assert.False(kullanici.CanPerform(izin));

        kullanici.Activate();

        Assert.Equal(beklenen, kullanici.CanPerform(izin));
    }

    [Theory]
    [MemberData(nameof(TumKombinasyonlar))]
    public void CanPerform_AktifPasifYenidenAktifDongusu_RolIzinlerineDoner(UserRole rol, Permission izin, bool beklenen)
    {
        User kullanici = Olustur(rol);
        Assert.Equal(beklenen, kullanici.CanPerform(izin));

        kullanici.Deactivate();
        Assert.False(kullanici.CanPerform(izin));

        kullanici.Activate();
        Assert.Equal(beklenen, kullanici.CanPerform(izin));
    }

    [Theory]
    [MemberData(nameof(TumKombinasyonlarIzinsiz))]
    public void CanPerform_YenidenPasiflestirilinceTumIzinlerReddedilir(UserRole rol, Permission izin)
    {
        User kullanici = Olustur(rol, isActive: false);

        kullanici.Activate();
        kullanici.Deactivate();

        Assert.False(kullanici.CanPerform(izin));
    }

    [Theory]
    [MemberData(nameof(TumKombinasyonlar))]
    public void Activate_AktifHesaptaIzinleriDegistirmez(UserRole rol, Permission izin, bool beklenen)
    {
        User kullanici = Olustur(rol);

        kullanici.Activate();

        Assert.Equal(beklenen, kullanici.CanPerform(izin));
    }
}
