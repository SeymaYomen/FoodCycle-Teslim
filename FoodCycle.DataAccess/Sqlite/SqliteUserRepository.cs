using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Users;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// <see cref="IUserRepository"/> SQLite uygulaması. E-posta karşılaştırması <c>EmailKey</c> sütunuyla yapılır (P-14, DD-46): anahtar değişmez
/// kültürle küçük harfe çevrilmiş e-postadır ve benzersizdir; <c>NOCASE</c> kullanılmaz (yalnızca ASCII'dir).
/// </summary>
internal sealed class SqliteUserRepository(SqliteUnitOfWork unitOfWork) : SqliteRepositoryBase(unitOfWork), IUserRepository
{
    private const string Columns = "Id, Role, Name, Email, PasswordHash, IsActive, OrganizationName, Address, LocationX, LocationY";

    public User? GetById(int id) =>
        Query($"SELECT {Columns} FROM Users WHERE Id = $id;", p => p.AddWithValue("$id", id), Map).FirstOrDefault() is { } record
            ? EntityRebuilder.Rebuild(record)
            : null;

    public User? GetByEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);

        var key = SqliteValues.EmailKey(email);
        return Query($"SELECT {Columns} FROM Users WHERE EmailKey = $key ORDER BY Id LIMIT 1;", p => p.AddWithValue("$key", key), Map)
            .FirstOrDefault() is { } record
            ? EntityRebuilder.Rebuild(record)
            : null;
    }

    public IReadOnlyList<User> GetAll() =>
        Query($"SELECT {Columns} FROM Users ORDER BY Id;", null, Map).Select(EntityRebuilder.Rebuild).ToList();

    public void Update(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        // Yalnızca değişebilir durum (aktiflik) kalıcılaştırılır; kayıt yoksa sözleşme gereği InvalidOperationException.
        var affected = Execute(
            "UPDATE Users SET IsActive = $active WHERE Id = $id;",
            p =>
            {
                p.AddWithValue("$active", user.IsActive ? 1 : 0);
                p.AddWithValue("$id", user.Id);
            });

        if (affected == 0)
        {
            throw new InvalidOperationException($"{user.Id} kimlikli kullanıcı bulunamadı.");
        }
    }

    /// <summary>Demo kullanıcılarını ekler: e-postası kayıtlı olanları atlar; bir kullanıcı eklenemezse (ör. kimlik çakışması) istisna yayılır ve iş birimi geri alınır.</summary>
    public User Add(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Id != 0)
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) kullanıcı eklenebilir.", nameof(user));
        }

        Uow.RequireWritable();
        var record = EntityRebuilder.ToRecord(user);
        var key = SqliteValues.EmailKey(record.Email);
        if (Query("SELECT 1 FROM Users WHERE EmailKey = $key LIMIT 1;", p => p.AddWithValue("$key", key), r => r.GetInt32(0)).Count > 0)
        {
            throw new InvalidOperationException("Bu e-posta adresiyle kayıtlı bir kullanıcı var.");
        }

        // Kimlik, mevcut en büyük kimliğin bir fazlasıdır; yazma transaction'ı (BEGIN IMMEDIATE) içinde hesaplandığından eş zamanlı iki
        // ekleme aynı kimliği alamaz. Kullanıcı silme olmadığından kimlik yeniden kullanılmaz.
        var newId = Query("SELECT COALESCE(MAX(Id), 0) + 1 FROM Users;", null, r => r.GetInt32(0)).Single();
        Insert(record with { Id = newId }, key);
        return GetById(newId) ?? throw new InvalidOperationException("Eklenen kullanıcı okunamadı.");
    }

    /// <summary>Kullanıcı tablosu boşsa hesabı ekler (ilk kurulum, DD-47); doluysa hiçbir şey yazmadan <c>false</c> döner.</summary>
    internal bool TryAddFirst(User user)
    {
        Uow.RequireWritable();

        if (Query("SELECT 1 FROM Users LIMIT 1;", null, r => r.GetInt32(0)).Count > 0)
        {
            return false;
        }

        return SeedIfMissing([user]) == 1;
    }

    internal int SeedIfMissing(IReadOnlyList<User> users)
    {
        Uow.RequireWritable();

        var added = 0;
        foreach (var user in users)
        {
            ArgumentNullException.ThrowIfNull(user);
            var record = EntityRebuilder.ToRecord(user);
            var key = SqliteValues.EmailKey(record.Email);

            if (Query("SELECT 1 FROM Users WHERE EmailKey = $key LIMIT 1;", p => p.AddWithValue("$key", key), r => r.GetInt32(0)).Count > 0)
            {
                continue;
            }

            Insert(record, key);
            added++;
        }

        return added;
    }

    private void Insert(UserRecord record, string key) =>
        Execute(
            """
            INSERT INTO Users (Id, Role, Name, Email, EmailKey, PasswordHash, IsActive, OrganizationName, Address, LocationX, LocationY)
            VALUES ($id, $role, $name, $email, $key, $hash, $active, $org, $address, $x, $y);
            """,
            p =>
            {
                p.AddWithValue("$id", record.Id);
                p.AddWithValue("$role", SqliteValues.ToDb(record.Role));
                p.AddWithValue("$name", record.Name);
                p.AddWithValue("$email", record.Email);
                p.AddWithValue("$key", key);
                p.AddWithValue("$hash", record.PasswordHash);
                p.AddWithValue("$active", record.IsActive ? 1 : 0);
                p.AddWithValue("$org", (object?)record.OrganizationName ?? DBNull.Value);
                p.AddWithValue("$address", (object?)record.Address ?? DBNull.Value);
                p.AddWithValue("$x", (object?)record.LocationX ?? DBNull.Value);
                p.AddWithValue("$y", (object?)record.LocationY ?? DBNull.Value);
            });

    private static UserRecord Map(Microsoft.Data.Sqlite.SqliteDataReader reader) => new(
        reader.GetInt32(0),
        SqliteValues.ParseEnum<UserRole>(reader.GetString(1), "Users.Role"),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.GetInt32(5) switch
        {
            0 => false,
            1 => true,
            _ => throw SqliteValues.Corrupt("Users.IsActive sütunu 0 veya 1 olmalıdır.")
        },
        NullableString(reader, 6),
        NullableString(reader, 7),
        reader.IsDBNull(8) ? null : reader.GetDouble(8),
        reader.IsDBNull(9) ? null : reader.GetDouble(9));
}
