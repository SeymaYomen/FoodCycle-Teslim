using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;

namespace FoodCycle.Tests.Contracts;

/// <summary>
/// Repository sözleşme testlerinin (DD-41) çalıştığı depoyu hazırlar. Faz 3'te sahte depo, Faz 4'te SQLite tarafından
/// uygulanır; sözleşme testleri bu arayüz dışında depoya özgü bir şey bilmez.
/// </summary>
/// <remarks>
/// Uygulayıcıdan beklenenler: her fixture boş bir depo kurar; <see cref="Factory"/> kısa bir yazma kilidi bekleme süresiyle
/// (en çok birkaç yüz milisaniye) yapılandırılmıştır; <see cref="SeedUsers"/> kullanıcıları doğrudan depoya koyar
/// (<c>IUserRepository</c>'de <c>Add</c> yoktur).
/// </remarks>
public interface IRepositoryContractFixture : IDisposable
{
    IUnitOfWorkFactory Factory { get; }

    /// <summary>Kullanıcıları, kimlikleriyle, commit edilmiş durumda depoya koyar.</summary>
    void SeedUsers(params User[] users);

    /// <summary>
    /// Depo yabancı anahtar uyguluyorsa (SQLite), sözleşme testlerinin kullandığı sabit kimliklerin (kullanıcı, kalem, talep, tahsis 1…12) var
    /// olmasını sağlar. Sahte depo bu kimlikleri doğrulamadığından hiçbir şey yapmaz.
    /// </summary>
    void SeedReferenceData(ReferenceData data);
}

/// <summary>Sözleşme testlerinin dayandığı, önceden var olması gereken kayıt grupları.</summary>
[Flags]
public enum ReferenceData
{
    None = 0,
    Users = 1,
    DonationItems = 2,
    NeedRequests = 4,
    Allocations = 8
}
