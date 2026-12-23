using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Requests;

namespace FoodCycle.Tests.Support.InMemory;

internal sealed class InMemoryNeedRequestRepository : INeedRequestRepository
{
    private readonly InMemoryUnitOfWork _uow;

    public InMemoryNeedRequestRepository(InMemoryUnitOfWork uow)
    {
        _uow = uow;
    }

    public NeedRequest Add(NeedRequest need)
    {
        ArgumentNullException.ThrowIfNull(need);

        if (need.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) talep eklenebilir.", nameof(need));
        }

        var state = _uow.RequireWritable("NeedRequests.Add");

        var saklanan = EntityRebuilder.ToRecord(need) with { Id = state.NextNeedRequestId++ };
        state.NeedRequests[saklanan.Id] = saklanan;
        return EntityRebuilder.Rebuild(saklanan);
    }

    public NeedRequest? GetById(int id) =>
        _uow.RequireUsable().NeedRequests.TryGetValue(id, out var kayit) ? EntityRebuilder.Rebuild(kayit) : null;

    public IReadOnlyList<NeedRequest> GetByRecipient(int recipientId) =>
        _uow.RequireUsable().NeedRequests.Values
            .Where(k => k.RecipientId == recipientId)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<NeedRequest> GetOpen() =>
        _uow.RequireUsable().NeedRequests.Values
            .Where(k => k.Status == NeedRequestStatus.Open)
            .OrderBy(k => k.Id)
            .Select(EntityRebuilder.Rebuild)
            .ToList();

    public IReadOnlyList<NeedRequest> GetAll() =>
        _uow.RequireUsable().NeedRequests.Values.OrderBy(k => k.Id).Select(EntityRebuilder.Rebuild).ToList();

    public void Update(NeedRequest need)
    {
        ArgumentNullException.ThrowIfNull(need);

        var state = _uow.RequireWritable("NeedRequests.Update");
        if (!state.NeedRequests.TryGetValue(need.Id, out var saklanan))
        {
            throw new InvalidOperationException($"{need.Id} kimlikli talep bulunamadı.");
        }

        // Kayıttan sonra yalnızca durum (kapanış) değişir (DD-42, P-3).
        state.NeedRequests[need.Id] = saklanan with { Status = need.Status };
    }
}
