using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// SQLite şeması (Faz 4, DD-46): tablolar, yabancı anahtarlar, CHECK kısıtları, benzersizlik, indeksler ve değişmezlik tetikleyicileri.
/// Şema sürümü <c>PRAGMA user_version</c> ile izlenir.
/// </summary>
/// <remarks>
/// <para>
/// <b>Değişmez ve iş kuralı ayrımı:</b> şemadaki kısıtlar yalnızca <i>saklanan durumun yapısal değişmezleridir</i> (kimlik ilişkileri, pozitif
/// miktar, tanımlı enum değerleri, UTC biçimi, rol–kurum alanı tutarlılığı, teslimat alanı sırası, denetim kaydı değişmezliği). Eşleştirme
/// uygunluğu, yetki, süre aşımı, kronoloji (P-8), "en az bir tarih" gibi iş kuralları Business'tadır ve şemaya yazılmaz; böylece iş kuralı
/// değişikliği veri tabanı geçişi gerektirmez.
/// </para>
/// <para>
/// <b>Tip eşlemesi:</b> SQLite dinamik tipli olduğundan tablolar <c>STRICT</c> tanımlanır ve her sütunun biçimi ayrıca CHECK ile denetlenir.
/// <c>STRICT</c> yalnızca kayıpsız dönüştürülemeyen değeri reddeder (ör. INTEGER sütuna <c>'bir'</c>); kayıpsız dönüşümlere izin verir: TEXT
/// sütuna verilen sayı metne, INTEGER sütuna verilen <c>'5'</c> sayıya çevrilir. Repository'ler değerleri her zaman doğru tiple bağlar. Enum değerleri adlarıyla (TEXT)
/// saklanır ve <c>IN (...)</c> listesiyle sınırlanır; liste Entities enum üyeleriyle birebir aynıdır ve bu eşitlik bir testle korunur. Zamanlar
/// UTC <c>O</c> biçiminde (<c>yyyy-MM-ddTHH:mm:ss.fffffffZ</c>, 28 karakter; sözlük sırası kronolojik sıradır) TEXT olarak, <c>decimal</c> miktarlar
/// kayıpsız kalmak için değişmez kültürlü onluk metin olarak saklanır; ikisi de yalnızca belirli bir biçimi kabul eden CHECK kısıtlıdır.
/// </para>
/// </remarks>
internal static class SqliteSchema
{
    public const int CurrentVersion = 1;

    // Entities enum üyeleriyle birebir aynı olmalıdır (SqliteSchemaTests ile doğrulanır).
    public const string UserRoles = "'Donor','Recipient','Volunteer','Admin'";
    public const string FoodCategories = "'BakeryGoods','FruitVegetable','PackagedGoods','DairyProducts','PreparedMeals'";
    public const string Units = "'Adet','Kg','Paket'";
    public const string StorageConditions = "'Ambient','Chilled','Frozen'";
    public const string Priorities = "'High','Medium','Low'";
    public const string NeedStatuses = "'Open','Closed'";
    public const string AllocationStatuses =
        "'Proposed','Accepted','Assigned','PickedUp','AwaitingConfirmation','Delivered','Rejected','Cancelled','Expired','DeliveryFailed'";

    /// <summary>Sütunun UTC <c>O</c> biçiminde 28 karakterlik zaman metni olduğunu denetleyen koşul.</summary>
    public static string Utc(string column) =>
        $"({column} IS NOT NULL AND typeof({column}) = 'text' AND length({column}) = 28 AND {column} GLOB " +
        "'[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]T[0-9][0-9]:[0-9][0-9]:[0-9][0-9].[0-9][0-9][0-9][0-9][0-9][0-9][0-9]Z')";

    public static string UtcOrNull(string column) => $"({column} IS NULL OR {Utc(column)})";

    /// <summary>Sütunun pozitif <c>decimal</c> metni (yalnızca rakam ve nokta, sıfırdan büyük) olduğunu denetleyen koşul.</summary>
    public static string PositiveDecimal(string column) =>
        $"({column} IS NOT NULL AND typeof({column}) = 'text' AND {column} GLOB '[0-9]*' AND {column} NOT GLOB '*[^0-9.]*' AND CAST({column} AS REAL) > 0)";

    public static string Script => $"""
        CREATE TABLE DatabaseInfo (
            Id   INTEGER NOT NULL PRIMARY KEY CHECK (Id = 1),
            Kind TEXT    NOT NULL CHECK (Kind IN ('Production','Demo'))
        ) STRICT;

        CREATE TABLE Users (
            Id               INTEGER NOT NULL PRIMARY KEY CHECK (Id > 0),
            Role             TEXT    NOT NULL CHECK (Role IN ({UserRoles})),
            Name             TEXT    NOT NULL CHECK (length(trim(Name)) > 0),
            Email            TEXT    NOT NULL CHECK (length(trim(Email)) > 0),
            EmailKey         TEXT    NOT NULL CHECK (length(EmailKey) > 0),
            PasswordHash     TEXT    NOT NULL CHECK (length(PasswordHash) > 0),
            IsActive         INTEGER NOT NULL CHECK (IsActive IN (0, 1)),
            OrganizationName TEXT    NULL,
            Address          TEXT    NULL,
            LocationX        REAL    NULL,
            LocationY        REAL    NULL,
            CHECK (
                (Role IN ('Donor','Recipient')
                    AND OrganizationName IS NOT NULL AND Address IS NOT NULL
                    AND LocationX IS NOT NULL AND LocationY IS NOT NULL)
                OR
                (Role IN ('Volunteer','Admin')
                    AND OrganizationName IS NULL AND Address IS NULL
                    AND LocationX IS NULL AND LocationY IS NULL))
        ) STRICT;
        CREATE UNIQUE INDEX UX_Users_EmailKey ON Users (EmailKey);

        CREATE TABLE Donations (
            Id        INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            DonorId   INTEGER NOT NULL REFERENCES Users (Id),
            CreatedAt TEXT    NOT NULL CHECK ({Utc("CreatedAt")})
        ) STRICT;
        CREATE INDEX IX_Donations_DonorId ON Donations (DonorId);

        CREATE TABLE DonationItems (
            Id               INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            DonationId       INTEGER NOT NULL REFERENCES Donations (Id),
            Category         TEXT    NOT NULL CHECK (Category IN ({FoodCategories})),
            ProductName      TEXT    NOT NULL CHECK (length(trim(ProductName)) > 0),
            TotalQuantity    TEXT    NOT NULL CHECK ({PositiveDecimal("TotalQuantity")}),
            Unit             TEXT    NOT NULL CHECK (Unit IN ({Units})),
            ExpiryAt         TEXT    NULL CHECK ({UtcOrNull("ExpiryAt")}),
            DeliveryDeadline TEXT    NULL CHECK ({UtcOrNull("DeliveryDeadline")}),
            StorageCondition TEXT    NOT NULL CHECK (StorageCondition IN ({StorageConditions})),
            IsShelfStable    INTEGER NOT NULL CHECK (IsShelfStable IN (0, 1)),
            PackagingInfo    TEXT    NULL
        ) STRICT;
        CREATE INDEX IX_DonationItems_DonationId ON DonationItems (DonationId);

        CREATE TABLE NeedRequests (
            Id                       INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            RecipientId              INTEGER NOT NULL REFERENCES Users (Id),
            CreatedAt                TEXT    NOT NULL CHECK ({Utc("CreatedAt")}),
            Category                 TEXT    NOT NULL CHECK (Category IN ({FoodCategories})),
            ProductName              TEXT    NOT NULL CHECK (length(trim(ProductName)) > 0),
            RequestedQuantity        TEXT    NOT NULL CHECK ({PositiveDecimal("RequestedQuantity")}),
            Unit                     TEXT    NOT NULL CHECK (Unit IN ({Units})),
            Priority                 TEXT    NOT NULL CHECK (Priority IN ({Priorities})),
            RequiredBy               TEXT    NOT NULL CHECK ({Utc("RequiredBy")}),
            AcceptedStorageCondition TEXT    NOT NULL CHECK (AcceptedStorageCondition IN ({StorageConditions})),
            Status                   TEXT    NOT NULL CHECK (Status IN ({NeedStatuses}))
        ) STRICT;
        CREATE INDEX IX_NeedRequests_RecipientId ON NeedRequests (RecipientId);
        CREATE INDEX IX_NeedRequests_Status ON NeedRequests (Status);

        CREATE TABLE Allocations (
            Id             INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            DonationItemId INTEGER NOT NULL REFERENCES DonationItems (Id),
            NeedRequestId  INTEGER NOT NULL REFERENCES NeedRequests (Id),
            Quantity       TEXT    NOT NULL CHECK ({PositiveDecimal("Quantity")}),
            Status         TEXT    NOT NULL CHECK (Status IN ({AllocationStatuses})),
            CreatedAt      TEXT    NOT NULL CHECK ({Utc("CreatedAt")}),
            ReservedUntil  TEXT    NOT NULL CHECK ({Utc("ReservedUntil")}),
            CHECK (ReservedUntil > CreatedAt)
        ) STRICT;
        CREATE INDEX IX_Allocations_DonationItemId ON Allocations (DonationItemId);
        CREATE INDEX IX_Allocations_NeedRequestId ON Allocations (NeedRequestId);
        CREATE INDEX IX_Allocations_Status ON Allocations (Status);

        CREATE TABLE Deliveries (
            Id           INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            AllocationId INTEGER NOT NULL UNIQUE REFERENCES Allocations (Id),
            VolunteerId  INTEGER NULL REFERENCES Users (Id),
            AssignedAt   TEXT    NULL CHECK ({UtcOrNull("AssignedAt")}),
            PickedUpAt   TEXT    NULL CHECK ({UtcOrNull("PickedUpAt")}),
            DropOffAt    TEXT    NULL CHECK ({UtcOrNull("DropOffAt")}),
            ConfirmedAt  TEXT    NULL CHECK ({UtcOrNull("ConfirmedAt")}),
            CHECK ((VolunteerId IS NULL) = (AssignedAt IS NULL)),
            CHECK (PickedUpAt IS NULL OR AssignedAt IS NOT NULL),
            CHECK (DropOffAt IS NULL OR PickedUpAt IS NOT NULL),
            CHECK (ConfirmedAt IS NULL OR DropOffAt IS NOT NULL)
        ) STRICT;
        CREATE INDEX IX_Deliveries_VolunteerId ON Deliveries (VolunteerId);

        CREATE TABLE AuditEvents (
            Id          INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            EntityType  TEXT    NOT NULL CHECK (length(trim(EntityType)) > 0),
            EntityId    INTEGER NOT NULL CHECK (EntityId > 0),
            Action      TEXT    NOT NULL CHECK (length(trim(Action)) > 0),
            ActorId     INTEGER NOT NULL CHECK (ActorId > 0) REFERENCES Users (Id),
            Timestamp   TEXT    NOT NULL CHECK ({Utc("Timestamp")}),
            Description TEXT    NOT NULL CHECK (length(trim(Description)) > 0)
        ) STRICT;
        CREATE INDEX IX_AuditEvents_Entity ON AuditEvents (EntityType, EntityId);
        CREATE INDEX IX_AuditEvents_ActorId ON AuditEvents (ActorId);

        CREATE TRIGGER TR_AuditEvents_NoUpdate BEFORE UPDATE ON AuditEvents
        BEGIN SELECT RAISE(ABORT, 'AuditEvents kayıtları değiştirilemez.'); END;

        CREATE TRIGGER TR_AuditEvents_NoDelete BEFORE DELETE ON AuditEvents
        BEGIN SELECT RAISE(ABORT, 'AuditEvents kayıtları silinemez.'); END;
        """;

    /// <summary>Şemayı gerekirse kurar ve sürümü doğrular; mevcut ve tanınmayan bir veri tabanının üzerine yazmaz.</summary>
    /// <exception cref="InvalidOperationException">Dosya tanınmayan tablolar içeriyorsa, sürümü desteklenmiyorsa veya türü farklıysa.</exception>
    public static void Initialize(SqliteConnection connection, SqliteDatabaseKind kind)
    {
        var version = ReadUserVersion(connection);

        if (version == 0)
        {
            if (HasAnyTable(connection))
            {
                throw new InvalidOperationException("Veri tabanı dosyası FoodCycle şemasına sahip değil ancak başka tablolar içeriyor; üzerine yazılmaz.");
            }

            // WAL kipi dosyada kalıcıdır; okuyucular yazıcıyı engellemez. Transaction dışında ayarlanır.
            Scalar(connection, "PRAGMA journal_mode = WAL;");

            using var transaction = connection.BeginTransaction(deferred: false);

            // Aynı anda başka bir süreç şemayı kurmuş olabilir; kilit altında yeniden denetlenir.
            if (ReadUserVersion(connection, transaction) == 0)
            {
                Execute(connection, transaction, Script);
                using (var insert = connection.CreateCommand())
                {
                    insert.Transaction = transaction;
                    insert.CommandText = "INSERT INTO DatabaseInfo (Id, Kind) VALUES (1, $kind);";
                    insert.Parameters.AddWithValue("$kind", kind.ToString());
                    insert.ExecuteNonQuery();
                }

                Execute(connection, transaction, $"PRAGMA user_version = {CurrentVersion};");
            }

            transaction.Commit();
            version = ReadUserVersion(connection);
        }

        if (version != CurrentVersion)
        {
            throw new InvalidOperationException(version > CurrentVersion
                ? $"Veri tabanı şema sürümü ({version}) bu uygulamanın desteklediğinden ({CurrentVersion}) yenidir."
                : $"Veri tabanı şema sürümü ({version}) için geçiş tanımlı değil.");
        }

        var stored = Scalar(connection, "SELECT Kind FROM DatabaseInfo WHERE Id = 1;") as string;
        if (!string.Equals(stored, kind.ToString(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Veri tabanı türü '{stored}'; '{kind}' olarak açılamaz.");
        }
    }

    private static int ReadUserVersion(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool HasAnyTable(SqliteConnection connection) =>
        Convert.ToInt32(Scalar(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';"),
            System.Globalization.CultureInfo.InvariantCulture) > 0;

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
