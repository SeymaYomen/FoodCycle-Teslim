using FoodCycle.DataAccess.Rebuilding;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>Altı SQLite repository'sinin ortak yardımcıları: iş birimi denetimi, parametre ekleme ve satır okuma.</summary>
internal abstract class SqliteRepositoryBase(SqliteUnitOfWork unitOfWork)
{
    protected SqliteUnitOfWork Uow { get; } = unitOfWork;

    /// <summary>Verilen SQL'i okuyup her satırı kayda dönüştürür. Bozuk satır <see cref="RebuildException"/> verir.</summary>
    protected List<T> Query<T>(string sql, Action<SqliteParameterCollection>? parameters, Func<SqliteDataReader, T> map)
    {
        Uow.RequireUsable();

        return Uow.Run(() =>
        {
            using var command = Uow.CreateCommand(sql);
            parameters?.Invoke(command.Parameters);
            using var reader = command.ExecuteReader();

            var list = new List<T>();
            while (reader.Read())
            {
                list.Add(map(reader));
            }

            return list;
        });
    }

    /// <summary>Yazma komutunu çalıştırır ve etkilenen satır sayısını döndürür.</summary>
    protected int Execute(string sql, Action<SqliteParameterCollection> parameters)
    {
        Uow.RequireWritable();

        return Uow.Run(() =>
        {
            using var command = Uow.CreateCommand(sql);
            parameters(command.Parameters);
            return command.ExecuteNonQuery();
        });
    }

    /// <summary><c>INSERT</c> çalıştırır ve eklenen satırın kalıcı kimliğini (<c>last_insert_rowid()</c>) döndürür.</summary>
    protected int Insert(string sql, Action<SqliteParameterCollection> parameters)
    {
        Uow.RequireWritable();

        return Uow.Run(() =>
        {
            using (var command = Uow.CreateCommand(sql))
            {
                parameters(command.Parameters);
                command.ExecuteNonQuery();
            }

            using var identity = Uow.CreateCommand("SELECT last_insert_rowid();");
            return Convert.ToInt32(identity.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        });
    }

    protected static string? NullableString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    protected static DateTime? NullableUtc(SqliteDataReader reader, int ordinal, string column) =>
        reader.IsDBNull(ordinal) ? null : SqliteValues.ParseUtc(reader.GetString(ordinal), column);
}
