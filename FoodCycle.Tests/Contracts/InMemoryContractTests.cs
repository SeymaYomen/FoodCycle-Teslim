using FoodCycle.Tests.Support.InMemory;

namespace FoodCycle.Tests.Contracts;

// Sözleşme testlerinin sahte depoya karşı çalışan somut sınıfları (DD-41). Faz 4'te SQLite için aynı soyut sınıfların
// alt sınıfları Trait("Depo", "SQLite") ile eklenir. Bu testlerin geçmesi gerçek SQLite transaction, kilit veya
// eşzamanlılık güvenliğinin kanıtı değildir.

[Trait("Depo", "Sahte")]
public sealed class InMemoryUnitOfWorkContractTests() : UnitOfWorkContractTests(() => new InMemoryContractFixture());

[Trait("Depo", "Sahte")]
public sealed class InMemoryUserRepositoryContractTests() : UserRepositoryContractTests(() => new InMemoryContractFixture());

[Trait("Depo", "Sahte")]
public sealed class InMemoryDonationRepositoryContractTests() : DonationRepositoryContractTests(() => new InMemoryContractFixture());

[Trait("Depo", "Sahte")]
public sealed class InMemoryNeedRequestRepositoryContractTests() : NeedRequestRepositoryContractTests(() => new InMemoryContractFixture());

[Trait("Depo", "Sahte")]
public sealed class InMemoryAllocationRepositoryContractTests() : AllocationRepositoryContractTests(() => new InMemoryContractFixture());

[Trait("Depo", "Sahte")]
public sealed class InMemoryDeliveryRepositoryContractTests() : DeliveryRepositoryContractTests(() => new InMemoryContractFixture());

[Trait("Depo", "Sahte")]
public sealed class InMemoryAuditEventRepositoryContractTests() : AuditEventRepositoryContractTests(() => new InMemoryContractFixture());
