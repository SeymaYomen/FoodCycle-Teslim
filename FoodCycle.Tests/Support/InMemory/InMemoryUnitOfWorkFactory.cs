using FoodCycle.DataAccess.Abstractions;

namespace FoodCycle.Tests.Support.InMemory;

/// <summary>
/// Sahte depo için <see cref="IUnitOfWorkFactory"/> (DD-41). <c>Write</c> modunda, hiçbir veri okunmadan önce tek yazma
/// kilidi alınır; alınamazsa <see cref="StoreBusyException"/> fırlatılır. <c>Read</c> modu kilitsizdir.
/// </summary>
internal sealed class InMemoryUnitOfWorkFactory : IUnitOfWorkFactory
{
    private readonly InMemoryStore _store;

    public InMemoryUnitOfWorkFactory(InMemoryStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public IUnitOfWork Begin(UnitOfWorkMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Tanımsız iş birimi modu.");
        }

        if (mode == UnitOfWorkMode.Read)
        {
            return new InMemoryUnitOfWork(_store, mode, _store.Snapshot(), lockHeld: false);
        }

        if (!_store.WriteLock.Wait(_store.LockTimeout))
        {
            throw new StoreBusyException("Veri deposu meşgul: yazma kilidi zamanında alınamadı.");
        }

        try
        {
            return new InMemoryUnitOfWork(_store, mode, _store.Snapshot(), lockHeld: true);
        }
        catch
        {
            _store.WriteLock.Release();
            throw;
        }
    }
}
