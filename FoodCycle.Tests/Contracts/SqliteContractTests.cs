using FoodCycle.Tests.Support.Sqlite;

namespace FoodCycle.Tests.Contracts;

// Aynı soyut sözleşme testlerinin gerçek SQLite'a karşı çalışan somut sınıfları (Faz 4, DD-41). Her test kendi geçici veri tabanı dosyasını kullanır.

[Trait("Depo", "SQLite")]
public sealed class SqliteUnitOfWorkContractTests() : UnitOfWorkContractTests(() => new SqliteContractFixture());

[Trait("Depo", "SQLite")]
public sealed class SqliteUserRepositoryContractTests() : UserRepositoryContractTests(() => new SqliteContractFixture());

[Trait("Depo", "SQLite")]
public sealed class SqliteDonationRepositoryContractTests() : DonationRepositoryContractTests(() => new SqliteContractFixture());

[Trait("Depo", "SQLite")]
public sealed class SqliteNeedRequestRepositoryContractTests() : NeedRequestRepositoryContractTests(() => new SqliteContractFixture());

[Trait("Depo", "SQLite")]
public sealed class SqliteAllocationRepositoryContractTests() : AllocationRepositoryContractTests(() => new SqliteContractFixture());

[Trait("Depo", "SQLite")]
public sealed class SqliteDeliveryRepositoryContractTests() : DeliveryRepositoryContractTests(() => new SqliteContractFixture());

[Trait("Depo", "SQLite")]
public sealed class SqliteAuditEventRepositoryContractTests() : AuditEventRepositoryContractTests(() => new SqliteContractFixture());
