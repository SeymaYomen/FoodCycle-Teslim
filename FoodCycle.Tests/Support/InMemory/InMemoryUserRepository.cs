using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Users;

namespace FoodCycle.Tests.Support.InMemory;

internal sealed class InMemoryUserRepository : IUserRepository
{
    private readonly InMemoryUnitOfWork _uow;

    public InMemoryUserRepository(InMemoryUnitOfWork uow)
    {
        _uow = uow;
    }

    public User? GetById(int id) =>
        _uow.RequireUsable().Users.TryGetValue(id, out var kayit) ? EntityRebuilder.Rebuild(kayit) : null;

    public User? GetByEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);

        var kayit = _uow.RequireUsable().Users.Values
            .OrderBy(k => k.Id)
            .FirstOrDefault(k => string.Equals(k.Email, email, StringComparison.OrdinalIgnoreCase));

        return kayit is null ? null : EntityRebuilder.Rebuild(kayit);
    }

    public IReadOnlyList<User> GetAll() =>
        _uow.RequireUsable().Users.Values.OrderBy(k => k.Id).Select(EntityRebuilder.Rebuild).ToList();

    public User Add(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) kullanıcı eklenebilir.", nameof(user));
        }

        var state = _uow.RequireWritable("Users.Add");
        var kayit = EntityRebuilder.ToRecord(user);
        if (state.Users.Values.Any(k => string.Equals(k.Email, kayit.Email, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Bu e-posta adresiyle kayıtlı bir kullanıcı var.");
        }

        var yeniId = state.Users.Count == 0 ? 1 : state.Users.Keys.Max() + 1;
        state.Users[yeniId] = kayit with { Id = yeniId };
        return EntityRebuilder.Rebuild(state.Users[yeniId]);
    }

    public void Update(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var state = _uow.RequireWritable("Users.Update");
        if (!state.Users.TryGetValue(user.Id, out var saklanan))
        {
            throw new InvalidOperationException($"{user.Id} kimlikli kullanıcı bulunamadı.");
        }

        // Yalnızca değişebilir durum (aktiflik) kalıcılaştırılır.
        state.Users[user.Id] = saklanan with { IsActive = user.IsActive };
    }
}
