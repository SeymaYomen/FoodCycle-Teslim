using System.Globalization;
using FoodCycle.DataAccess.Abstractions;
using FoodCycle.Entities.Users;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// SQLite veri deposu (Faz 4, DD-41, DD-46, DD-47): <see cref="IUnitOfWorkFactory"/>, demo kullanıcı ekleme (<see cref="IUserSeeder"/>) ve
/// üretim veri tabanının ilk kurulumu (<see cref="IInitialSetupStore"/>) uygulaması.
/// Her iş birimi kendi bağlantısını açar ve havuz kullanılmaz; böylece <c>Dispose</c> sonrası dosya tutamağı bırakılır. Her bağlantıda
/// yabancı anahtarlar zorunlu açılır ve doğrulanır, <c>busy_timeout</c> ayarlanır.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kilit:</b> <c>Write</c> iş birimi <c>BEGIN IMMEDIATE</c> ile açılır; yazma kilidi hiçbir veri okunmadan önce alınır (DD-26). WAL kipinde
/// okuyucular yazıcıyı ve yazıcı okuyucuları engellemez; aynı anda tek yazıcı olabilir. Kilit <see cref="SqliteDatabaseOptions.BusyTimeout"/>
/// (saniyeye yukarı yuvarlanır) içinde alınamazsa <see cref="StoreBusyException"/> fırlatılır ve hiçbir kayıt yazılmaz. Bekleme tek bir
/// mekanizmayla yapılır: Microsoft.Data.Sqlite komut zaman aşımı (<c>Default Timeout</c>) meşgul durumda yeniden dener; SQLite'ın kendi
/// <c>busy_timeout</c> değeri 0'dır. İkisi birlikte kullanılsaydı süreler toplanırdı (ölçüm: varsayılan 30 saniye eklenmişti).
/// </para>
/// <para>
/// <b>Üretim ve demo:</b> dosya türü (<see cref="SqliteDatabaseKind"/>) oluşturulurken yazılır; farklı türle açma reddedilir. Var olan dosya
/// silinmez veya üzerine yazılmaz.
/// </para>
/// </remarks>
public sealed class SqliteDataStore : IUnitOfWorkFactory, IUserSeeder, IInitialSetupStore
{
    private readonly string _connectionString;

    private SqliteDataStore(string connectionString, SqliteDatabaseKind kind)
    {
        _connectionString = connectionString;
        Kind = kind;
    }

    public SqliteDatabaseKind Kind { get; }

    public bool IsDemoDatabase => Kind == SqliteDatabaseKind.Demo;

    /// <inheritdoc/>
    public bool IsProductionDatabase => Kind == SqliteDatabaseKind.Production;

    /// <summary>Veri tabanını açar; dosya yoksa (klasörüyle birlikte) oluşturur ve şemayı kurar, varsa şema sürümünü ve türünü doğrular.</summary>
    /// <exception cref="ArgumentException">Yol boş, göreli veya <c>:memory:</c> ise.</exception>
    /// <exception cref="InvalidOperationException">Dosya tanınmayan bir veri tabanıysa, sürümü desteklenmiyorsa veya türü farklıysa.</exception>
    /// <exception cref="StoreBusyException">Şema kurulurken kilit alınamazsa.</exception>
    public static SqliteDataStore Open(SqliteDatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var path = options.DatabasePath;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("Veri tabanı yolu tam (mutlak) bir dosya yolu olmalıdır.", nameof(options));
        }

        if (!Enum.IsDefined(options.Kind))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Kind, "Tanımsız veri tabanı türü.");
        }

        var busy = options.BusyTimeout ?? SqliteDatabaseOptions.DefaultBusyTimeout;
        if (busy <= TimeSpan.Zero || busy > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(options), busy, "Kilit bekleme süresi sıfırdan büyük ve en çok 5 dakika olmalıdır.");
        }

        // Komut zaman aşımı 0 "sınırsız bekle" anlamına geldiğinden en az 1 saniyedir.
        var busySeconds = Math.Max(1, (int)Math.Ceiling(busy.TotalSeconds));

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true,
            DefaultTimeout = busySeconds
        }.ToString();

        var store = new SqliteDataStore(connectionString, options.Kind);

        using var connection = store.OpenConnection();
        try
        {
            SqliteSchema.Initialize(connection, options.Kind);
        }
        catch (SqliteException exception) when (IsBusy(exception))
        {
            throw new StoreBusyException("Veri deposu meşgul: şema kurulurken kilit alınamadı.", exception);
        }

        return store;
    }

    public IUnitOfWork Begin(UnitOfWorkMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Tanımsız iş birimi modu.");
        }

        var connection = OpenConnection();
        try
        {
            if (mode == UnitOfWorkMode.Read)
            {
                Pragma(connection, "PRAGMA query_only = ON;");
            }

            // Write: BEGIN IMMEDIATE, yazma kilidini hiçbir veri okunmadan önce alır. Read: ertelenmiş okuma transaction'ı, ilk okumada
            // tutarlı bir anlık görüntü (snapshot) kurar.
            var transaction = connection.BeginTransaction(deferred: mode == UnitOfWorkMode.Read);
            return new SqliteUnitOfWork(connection, transaction, mode);
        }
        catch (SqliteException exception) when (IsBusy(exception))
        {
            connection.Dispose();
            throw new StoreBusyException("Veri deposu meşgul: yazma kilidi zamanında alınamadı.", exception);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    public int SeedUsersIfMissing(IReadOnlyList<User> users)
    {
        ArgumentNullException.ThrowIfNull(users);

        if (!IsDemoDatabase)
        {
            throw new InvalidOperationException("Demo kullanıcıları yalnızca demo veri tabanına eklenebilir.");
        }

        using var unitOfWork = (SqliteUnitOfWork)Begin(UnitOfWorkMode.Write);
        var result = unitOfWork.SeedUsers(users);
        unitOfWork.Commit();
        return result;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Boşluk denetimi ve ekleme aynı <c>BEGIN IMMEDIATE</c> transaction'ındadır: eş zamanlı ikinci kurulum kilidi birincinin commit'inden sonra
    /// alır, tabloyu dolu görür ve hiçbir şey yazmaz. Ekleme başarısız olursa transaction geri alınır.
    /// </remarks>
    public bool TryAddFirstUser(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (!IsProductionDatabase)
        {
            throw new InvalidOperationException("İlk kurulum yalnızca üretim veri tabanında yapılabilir.");
        }

        using var unitOfWork = (SqliteUnitOfWork)Begin(UnitOfWorkMode.Write);
        if (!unitOfWork.TryAddFirstUser(user))
        {
            return false;
        }

        unitOfWork.Commit();
        return true;
    }

    internal static bool IsBusy(SqliteException exception) =>
        exception.SqliteErrorCode is 5 or 6; // SQLITE_BUSY, SQLITE_LOCKED

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            Pragma(connection, "PRAGMA busy_timeout = 0;"); // bekleme Default Timeout ile yapılır
            Pragma(connection, "PRAGMA foreign_keys = ON;");

            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA foreign_keys;";
            if (Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
            {
                throw new InvalidOperationException("Yabancı anahtar denetimi açılamadı; veri tabanı güvenli kullanılamaz.");
            }

            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void Pragma(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
