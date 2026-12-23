using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// SQLite <see cref="IUnitOfWork"/> (DD-41): tek bağlantı ve tek transaction; altı repository da bu transaction'ı paylaşır. <c>Commit</c> çağrılmadan
/// <c>Dispose</c> edilen iş birimi geri alınır; <c>Commit</c> hata verirse iş birimi atılmış sayılır, transaction geri alınır ve bağlantı (dolayısıyla
/// yazma kilidi) bırakılır.
/// </summary>
internal sealed class SqliteUnitOfWork : IUnitOfWork
{
    private enum State
    {
        Active,
        Committed,
        Failed,
        Disposed
    }

    private readonly SqliteConnection _connection;
    private SqliteTransaction? _transaction;
    private State _state = State.Active;

    public SqliteUnitOfWork(SqliteConnection connection, SqliteTransaction transaction, UnitOfWorkMode mode)
    {
        _connection = connection;
        _transaction = transaction;
        Mode = mode;

        Users = new SqliteUserRepository(this);
        Donations = new SqliteDonationRepository(this);
        NeedRequests = new SqliteNeedRequestRepository(this);
        Allocations = new SqliteAllocationRepository(this);
        Deliveries = new SqliteDeliveryRepository(this);
        AuditEvents = new SqliteAuditEventRepository(this);
    }

    public UnitOfWorkMode Mode { get; }

    public IUserRepository Users { get; }

    public IDonationRepository Donations { get; }

    public INeedRequestRepository NeedRequests { get; }

    public IAllocationRepository Allocations { get; }

    public IDeliveryRepository Deliveries { get; }

    public IAuditEventRepository AuditEvents { get; }

    /// <summary>Okuma için kullanılabilirliği denetler: atılmış iş birimi <see cref="ObjectDisposedException"/>, tamamlanmış olan <see cref="InvalidOperationException"/> verir.</summary>
    internal void RequireUsable()
    {
        switch (_state)
        {
            case State.Disposed:
                throw new ObjectDisposedException(nameof(SqliteUnitOfWork), "İş birimi atılmış.");
            case State.Committed or State.Failed:
                throw new InvalidOperationException("İş birimi tamamlanmış; yeniden kullanılamaz.");
        }
    }

    internal void RequireWritable()
    {
        RequireUsable();

        if (Mode != UnitOfWorkMode.Write)
        {
            throw new InvalidOperationException("Okuma modundaki iş biriminde yazma yapılamaz.");
        }
    }

    /// <summary>Transaction'a bağlı yeni bir komut oluşturur. Parametreler her zaman parametre nesneleriyle verilir; SQL'e değer eklenmez.</summary>
    internal SqliteCommand CreateCommand(string sql)
    {
        var command = _connection.CreateCommand();
        command.Transaction = _transaction;
        command.CommandText = sql;
        return command;
    }

    /// <summary>Kilit veya meşguliyet hatalarını <see cref="StoreBusyException"/> olarak bildirir; diğer hatalar olduğu gibi yayılır.</summary>
    internal T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (SqliteException exception) when (SqliteDataStore.IsBusy(exception))
        {
            throw new StoreBusyException("Veri deposu meşgul: işlem tamamlanamadı.", exception);
        }
    }

    public void Commit()
    {
        if (_state == State.Disposed)
        {
            throw new ObjectDisposedException(nameof(SqliteUnitOfWork), "İş birimi atılmış.");
        }

        if (_state != State.Active)
        {
            throw new InvalidOperationException("İş birimi zaten tamamlanmış; ikinci kez commit edilemez.");
        }

        if (Mode != UnitOfWorkMode.Write)
        {
            throw new InvalidOperationException("Okuma modundaki iş birimi commit edilemez.");
        }

        _state = State.Failed; // Commit başarıyla bitmedikçe iş birimi başarısız sayılır.

        try
        {
            _transaction!.Commit();
            _state = State.Committed;
        }
        catch (SqliteException exception) when (SqliteDataStore.IsBusy(exception))
        {
            throw new StoreBusyException("Veri deposu meşgul: commit tamamlanamadı.", exception);
        }
        finally
        {
            Release();
        }
    }

    public void Dispose()
    {
        if (_state == State.Disposed)
        {
            return;
        }

        _state = State.Disposed;
        Release();
    }

    /// <summary>Kullanıcıları (demo) ekler; yalnızca <see cref="SqliteDataStore.SeedUsersIfMissing"/> çağırır.</summary>
    internal int SeedUsers(IReadOnlyList<User> users) => ((SqliteUserRepository)Users).SeedIfMissing(users);

    internal bool TryAddFirstUser(User user) => ((SqliteUserRepository)Users).TryAddFirst(user);

    // Bağlantıyı kapatmak commit edilmemiş transaction'ı geri alır ve yazma kilidini bırakır.
    private void Release()
    {
        try
        {
            _transaction?.Dispose();
        }
        finally
        {
            _transaction = null;
            _connection.Dispose();
        }
    }
}
