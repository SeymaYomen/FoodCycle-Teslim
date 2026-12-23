using FoodCycle.DataAccess.Sqlite;
using Microsoft.Data.Sqlite;

namespace FoodCycle.Tests.Support.Sqlite;

/// <summary>
/// Her test için izole, geçici ve gerçek bir SQLite veri tabanı dosyası (Faz 4, DD-46). Dosya, işletim sisteminin geçici klasöründe benzersiz bir alt
/// klasörde oluşturulur; üretim ve demo konumlarına (<see cref="SqliteDatabaseLocation"/>) hiçbir zaman dokunulmaz. <c>Dispose</c> klasörü siler.
/// </summary>
internal sealed class SqliteTestDatabase : IDisposable
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "FoodCycle.Tests");

    private readonly string _directory;

    public SqliteTestDatabase(
        SqliteDatabaseKind kind = SqliteDatabaseKind.Demo,
        TimeSpan? busyTimeout = null,
        string? existingDirectory = null)
    {
        _directory = existingDirectory ?? Path.Combine(Root, Guid.NewGuid().ToString("N"));
        DatabasePath = Path.Combine(_directory, "test.db");
        Kind = kind;
        BusyTimeout = busyTimeout ?? TimeSpan.FromMilliseconds(250);

        // Güvenlik: test veri tabanı hiçbir zaman üretim veya demo konumunda olamaz.
        foreach (var production in new[] { SqliteDatabaseKind.Production, SqliteDatabaseKind.Demo })
        {
            if (string.Equals(Path.GetFullPath(DatabasePath), Path.GetFullPath(SqliteDatabaseLocation.GetDefaultPath(production)), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Test veri tabanı üretim veya demo konumunda olamaz.");
            }
        }

        Store = SqliteDataStore.Open(new SqliteDatabaseOptions(DatabasePath, kind, BusyTimeout));
    }

    public string DatabasePath { get; }

    public SqliteDatabaseKind Kind { get; }

    public TimeSpan BusyTimeout { get; }

    public SqliteDataStore Store { get; }

    /// <summary>Aynı dosyayı yeniden açar (uygulamanın kapatılıp açılmasının karşılığı); dosya silinmez.</summary>
    public SqliteDataStore Reopen(TimeSpan? busyTimeout = null) =>
        SqliteDataStore.Open(new SqliteDatabaseOptions(DatabasePath, Kind, busyTimeout ?? BusyTimeout));

    /// <summary>
    /// Deponun dışından, ham bir bağlantı açar (bozuk veri hazırlamak, tetikleyici eklemek veya şemayı incelemek için). Havuz yoktur; çağıran kapatır.
    /// </summary>
    public SqliteConnection OpenRaw(bool foreignKeys = true)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            ForeignKeys = foreignKeys
        }.ToString());
        connection.Open();
        return connection;
    }

    public void Execute(string sql, bool foreignKeys = true, bool ignoreCheckConstraints = false)
    {
        using var connection = OpenRaw(foreignKeys);
        if (ignoreCheckConstraints)
        {
            Run(connection, "PRAGMA ignore_check_constraints = ON;");
        }

        Run(connection, sql);
    }

    public T Scalar<T>(string sql)
    {
        using var connection = OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)Convert.ChangeType(command.ExecuteScalar()!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, recursive: true);
                }

                return;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
