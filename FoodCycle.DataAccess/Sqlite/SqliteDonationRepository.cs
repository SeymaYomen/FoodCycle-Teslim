using FoodCycle.DataAccess.Abstractions;
using FoodCycle.DataAccess.Rebuilding;
using FoodCycle.Entities.Donations;
using FoodCycle.Entities.Food;
using Microsoft.Data.Sqlite;

namespace FoodCycle.DataAccess.Sqlite;

/// <summary>
/// <see cref="IDonationRepository"/> SQLite uygulaması. Bağış ve kalemleri aynı iş biriminde eklenir; kalemler bağışın kalıcı kimliğiyle
/// ilişkilendirilir. Kayıttan sonra düzenleme ve silme yoktur (DD-42, P-3).
/// </summary>
internal sealed class SqliteDonationRepository(SqliteUnitOfWork unitOfWork) : SqliteRepositoryBase(unitOfWork), IDonationRepository
{
    private const string DonationColumns = "Id, DonorId, CreatedAt";

    private const string ItemColumns =
        "Id, DonationId, Category, ProductName, TotalQuantity, Unit, ExpiryAt, DeliveryDeadline, StorageCondition, IsShelfStable, PackagingInfo";

    public Donation Add(Donation donation)
    {
        ArgumentNullException.ThrowIfNull(donation);

        if (donation.Id != 0 || donation.Items.Any(item => item.Id != 0))
        {
            throw new ArgumentException("Yalnızca kaydedilmemiş (Id = 0) bağış ve kalemler eklenebilir.", nameof(donation));
        }

        Uow.RequireWritable();
        var record = EntityRebuilder.ToRecord(donation);

        var donationId = Insert(
            "INSERT INTO Donations (DonorId, CreatedAt) VALUES ($donor, $created);",
            p =>
            {
                p.AddWithValue("$donor", record.DonorId);
                p.AddWithValue("$created", SqliteValues.ToDb(record.CreatedAt));
            });

        foreach (var item in record.Items)
        {
            Insert(
                """
                INSERT INTO DonationItems (DonationId, Category, ProductName, TotalQuantity, Unit, ExpiryAt, DeliveryDeadline,
                                           StorageCondition, IsShelfStable, PackagingInfo)
                VALUES ($donation, $category, $name, $quantity, $unit, $expiry, $deadline, $storage, $shelf, $packaging);
                """,
                p =>
                {
                    p.AddWithValue("$donation", donationId);
                    p.AddWithValue("$category", SqliteValues.ToDbOrNull(item.Category));
                    p.AddWithValue("$name", (object?)item.ProductName ?? DBNull.Value);
                    p.AddWithValue("$quantity", SqliteValues.ToDb(item.TotalQuantity));
                    p.AddWithValue("$unit", SqliteValues.ToDbOrNull(item.Unit));
                    p.AddWithValue("$expiry", SqliteValues.ToDbOrNull(item.ExpiryAt));
                    p.AddWithValue("$deadline", SqliteValues.ToDbOrNull(item.DeliveryDeadline));
                    p.AddWithValue("$storage", SqliteValues.ToDbOrNull(item.StorageCondition));
                    p.AddWithValue("$shelf", item.IsShelfStable ? 1 : 0);
                    p.AddWithValue("$packaging", (object?)item.PackagingInfo ?? DBNull.Value);
                });
        }

        return GetById(donationId) ?? throw new InvalidOperationException("Eklenen bağış okunamadı.");
    }

    public Donation? GetById(int id) =>
        Load("WHERE Id = $id", p => p.AddWithValue("$id", id)).FirstOrDefault();

    public Donation? GetByItemId(int itemId) =>
        Load("WHERE Id = (SELECT DonationId FROM DonationItems WHERE Id = $item)", p => p.AddWithValue("$item", itemId)).FirstOrDefault();

    public IReadOnlyList<Donation> GetByDonor(int donorId) =>
        Load("WHERE DonorId = $donor", p => p.AddWithValue("$donor", donorId));

    public IReadOnlyList<Donation> GetAll() => Load(string.Empty, null);

    // Bağışlar ve yalnızca onlara ait kalemler aynı iş biriminde (tutarlı görünümle) okunur; kalemler tek sorguda gruplanır.
    // whereClause yalnızca bu sınıftaki sabit SQL parçalarıdır; değerler parametre olarak bağlanır.
    private List<Donation> Load(string whereClause, Action<SqliteParameterCollection>? parameters)
    {
        var donations = Query(
            $"SELECT {DonationColumns} FROM Donations {whereClause} ORDER BY Id;",
            parameters,
            reader => (Id: reader.GetInt32(0), DonorId: reader.GetInt32(1), CreatedAt: SqliteValues.ParseUtc(reader.GetString(2), "Donations.CreatedAt")));

        if (donations.Count == 0)
        {
            return [];
        }

        var items = Query(
                $"SELECT {ItemColumns} FROM DonationItems WHERE DonationId IN (SELECT Id FROM Donations {whereClause}) ORDER BY DonationId, Id;",
                parameters,
                MapItem)
            .ToLookup(item => item.DonationId);

        return donations
            .Select(d => EntityRebuilder.Rebuild(new DonationRecord(d.Id, d.DonorId, d.CreatedAt, items[d.Id].ToArray())))
            .ToList();
    }

    private static DonationItemRecord MapItem(SqliteDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetInt32(1),
        SqliteValues.ParseEnum<FoodCategory>(reader.GetString(2), "DonationItems.Category"),
        reader.GetString(3),
        SqliteValues.ParseDecimal(reader.GetString(4), "DonationItems.TotalQuantity"),
        SqliteValues.ParseEnum<Unit>(reader.GetString(5), "DonationItems.Unit"),
        NullableUtc(reader, 6, "DonationItems.ExpiryAt"),
        NullableUtc(reader, 7, "DonationItems.DeliveryDeadline"),
        SqliteValues.ParseEnum<StorageCondition>(reader.GetString(8), "DonationItems.StorageCondition"),
        reader.GetInt32(9) switch
        {
            0 => false,
            1 => true,
            _ => throw SqliteValues.Corrupt("DonationItems.IsShelfStable sütunu 0 veya 1 olmalıdır.")
        },
        NullableString(reader, 10));
}
