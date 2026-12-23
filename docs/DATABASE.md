# FoodCycle — SQLite veri tabanı (Faz 4)

> Kararlar: `DESIGN_DECISIONS.md` DD-26, DD-38, DD-41, DD-43 (P-14, P-17), DD-46, DD-47, DD-49. Kod: `FoodCycle.DataAccess/Sqlite`.

## 1. Dosya konumu ve türü

| Tür | Varsayılan konum | Amaç |
|---|---|---|
| `Production` | `%LOCALAPPDATA%\FoodCycle\foodcycle.db` | Gerçek kullanım. Demo kullanıcı eklenemez. |
| `Demo` | `%LOCALAPPDATA%\FoodCycle\foodcycle-demo.db` | Demo ve sunum. Demo hesapları yalnızca burada oluşturulur. |

- Konum çalışma zamanında `SqliteDatabaseLocation.GetDefaultPath` ile türetilir; kaynak koda kişisel yol yazılmaz. Çağıran başka bir tam (mutlak) yol verebilir; `:memory:` ve göreli yol kabul edilmez.
- Tür, dosya oluşturulurken `DatabaseInfo` tablosuna yazılır ve sonradan değişmez; farklı türle açma reddedilir.
- `SqliteDataStore.Open` dosya yoksa klasörüyle birlikte oluşturur ve şemayı kurar. Var olan dosya silinmez ve üzerine yazılmaz: FoodCycle şeması olmayan ama tablo içeren dosya, daha yeni şema sürümü veya tanımsız geçiş reddedilir.
- Testler her test için işletim sisteminin geçici klasöründe (`%TEMP%\FoodCycle.Tests\<guid>\test.db`) ayrı bir dosya açar ve test sonunda siler; üretim ve demo konumlarına dokunmaz.

## 2. Bağlantı, transaction ve kilit

- Her iş birimi (`IUnitOfWork`) kendi bağlantısını açar; bağlantı havuzu kapalıdır. Her bağlantıda yabancı anahtar denetimi açılır ve doğrulanır.
- Dosya WAL kipindedir: okuyucular yazıcıyı, yazıcı okuyucuları engellemez; aynı anda tek yazıcı vardır.
- `Write` iş birimi `BEGIN IMMEDIATE` ile açılır; yazma kilidi hiçbir veri okunmadan önce alınır (DD-26). `Read` iş birimi ertelenmiş transaction ve `query_only` kullanır; commit edilmemiş yazımları görmez.
- Kilit `BusyTimeout` (varsayılan 5 saniye, saniyeye yukarı yuvarlanır) içinde alınamazsa `StoreBusyException` fırlatılır; Business bunu yeniden denenebilir bir mesaja çevirir.
- `Commit` çağrılmadan atılan iş birimi geri alınır. `Commit` hata verirse transaction geri alınır, bağlantı kapanır ve kilit bırakılır.
- Bütün değerler SQL parametreleriyle bağlanır; SQL metnine kullanıcı değeri eklenmez.

## 3. Şema (sürüm 1)

Şema sürümü `PRAGMA user_version` ile izlenir. Bütün tablolar `STRICT`'tir. `STRICT` yalnızca kayıpsız dönüştürülemeyen değeri reddeder (ör. INTEGER sütuna `'bir'`); kayıpsız dönüşümlere izin verir: TEXT sütuna verilen sayı (`5.5`) metne, INTEGER sütuna verilen sayısal metin (`'7'`) sayıya çevrilir. Biçim denetimi bu nedenle ayrıca CHECK kısıtlarıyla yapılır; repository'ler değerleri her zaman doğru tiple bağlar ve uygulama dışından ham SQL ile veri girmek desteklenmez.

| Tablo | Anahtar ve ilişkiler | Başlıca kısıtlar |
|---|---|---|
| `DatabaseInfo` | `Id = 1` | `Kind IN ('Production','Demo')` |
| `Users` | `Id` (varlık kimliği) | `Role` enum adı; `EmailKey` benzersiz; `IsActive IN (0,1)`; Donor/Recipient için kurum adı, adres ve konum dolu, Volunteer/Admin için boş |
| `Donations` | `Id` otomatik; `DonorId → Users` | `CreatedAt` UTC biçimi |
| `DonationItems` | `Id` otomatik; `DonationId → Donations` | kategori, birim ve saklama koşulu enum adı; `TotalQuantity > 0`; zamanlar UTC veya boş |
| `NeedRequests` | `Id` otomatik; `RecipientId → Users` | `RequestedQuantity > 0`; öncelik ve durum enum adı |
| `Allocations` | `Id` otomatik; `DonationItemId → DonationItems`, `NeedRequestId → NeedRequests` | `Quantity > 0`; durum enum adı (10 değer); `ReservedUntil > CreatedAt` |
| `Deliveries` | `Id` otomatik; `AllocationId → Allocations` (benzersiz), `VolunteerId → Users` | gönüllü ile atama zamanı birlikte dolu; teslim alma → bırakma → onay sırası |
| `AuditEvents` | `Id` otomatik; `ActorId → Users` | `EntityId > 0`; boş olmayan metinler; `UPDATE` ve `DELETE` tetikleyicilerle reddedilir |

Değer biçimleri:

- **Zaman:** UTC, `O` biçiminde 28 karakterlik metin (`2026-12-09T12:00:00.0000000Z`); sözlük sırası zaman sırasıdır. UTC olmayan değer yazılmaz ve okunmaz.
- **Miktar:** `decimal`, değişmez kültürlü onluk metin olarak saklanır; kayıpsızdır (`0.0000000000000000000000000001` ve `79228162514264337593543950335` dahil).
- **Enum:** üye adı (ör. `Proposed`); izin verilen liste Entities enum üyeleriyle aynıdır ve test ile korunur.
- **E-posta:** `Email` girildiği gibi, `EmailKey` = `ToLowerInvariant(Email)` olarak saklanır; arama ve benzersizlik `EmailKey` üzerinde sıralı (ordinal) karşılaştırmayla yapılır (P-14). Sonuç çalışma kültüründen bağımsızdır; SQLite `NOCASE` kullanılmaz.

| Durum | Sonuç |
|---|---|
| ASCII harfler (`A`/`a`, `I`/`i` dahil) | Eşleşir |
| `Ç/ç`, `Ğ/ğ`, `Ö/ö`, `Ş/ş`, `Ü/ü` | Eşleşir |
| `İ` (U+0130) | Değişmez kültürde küçültülmez; yalnızca kendisiyle eşleşir (`İNCE@` = `İnce@`, `İNCE@` ≠ `ince@`) |
| `ı` (U+0131) | Yalnızca kendisiyle eşleşir (`ışık@` ≠ `IŞIK@`) |
| Unicode normalizasyonu (NFC/NFD), boşluk | Yapılmaz; kırpma çağıranın işidir |

  Değişmez kültür Türkçe dil kuralı değildir: Türkçede aynı sayılabilecek `İNCE@…` ve `ince@…` iki ayrı hesap olabilir. Hesap kimliği politikası değiştirilmemiştir; gerekirse (ör. yalnızca ASCII e-posta kabul etmek) ayrı karar gerekir.

Şemadaki kısıtlar yalnızca saklanan durumun yapısal değişmezleridir. Eşleştirme uygunluğu, yetki, süre aşımı, teslimat kronolojisi (P-8) ve miktar muhasebesi (BR-06, BR-08) Business katmanındadır.

## 4. Repository'ler ve yeniden kurma

- Altı repository (`Users`, `Donations`, `NeedRequests`, `Allocations`, `Deliveries`, `AuditEvents`) `DataAccess.Abstractions` sözleşmelerini uygular; silme yoktur.
- `Add`, kalıcı kimlikli yeni bir örnek döndürür; verilen örnek değişmez. `Users.Add` (DD-49) yalnızca Admin'in hesap oluşturma işleminden çağrılır; yeni kimlik yazma transaction'ı içinde `MAX(Id) + 1` olarak verilir ve aynı `EmailKey` ikinci kez eklenemez. `Update`, bulunmayan kayıt için `InvalidOperationException` verir. `Allocations.TryUpdate`, durum koşullu tek `UPDATE` ile çalışır ve durum uyuşmazsa ya da kayıt yoksa `false` döndürür.
- Okunan satırlar kayıt tiplerine dönüştürülür ve yalnızca `EntityRebuilder` ile Entities nesnesine çevrilir. Bozuk satır `RebuildException` ile reddedilir.

## 5. Demo hesapları (P-17)

- Business'taki `DemoDataSeeder.SeedDemoUsers()` yalnızca `Demo` türündeki veri tabanına beş hesap ekler: Fırın (Donor), Aşevi ve Öğrenci Merkezi (Recipient), Gönüllü (Volunteer), Yönetici (Admin). E-posta alanı `foodcycle.example` ayrılmış alan adıdır.
- Parola kaynak kodda yoktur: her yeni hesap için rastgele 16 karakterlik parola üretilir, yalnızca PBKDF2 özeti saklanır ve açık metin yalnızca oluşturma sonucunda bir kez döner. Yeniden çalıştırma hesapları çoğaltmaz, değiştirmez ve parola göstermez. Parola kaybedilirse demo veri tabanı silinip yeniden oluşturulmalıdır (sıfırlama işlevi yoktur).
- Demo iş verisi (bağış, talep, tahsis) oluşturulmaz.
- Kullanım: arayüz bileşim noktası (Faz 5) `SqliteDataStore.Open(new SqliteDatabaseOptions(SqliteDatabaseLocation.GetDefaultPath(SqliteDatabaseKind.Demo), SqliteDatabaseKind.Demo))` ile demo deposunu açar ve `new DemoDataSeeder(store, store, new PasswordHasher()).SeedDemoUsers()` sonucundaki `NewCredentials` listesini kullanıcıya bir kez gösterir. Üretim türündeki depoda çağrı `InvalidOperationException` ile reddedilir. Bu çağrı Faz 4'te yalnızca testlerde yapılır (`SqliteServiceIntegrationTests`); gerçek `%LOCALAPPDATA%` dosyası oluşturulmamıştır. Faz 5'te bu çağrı `FoodCycle.AppHost` içindeki `AppComposition`'dadır (`--demo` seçeneği); yeni parolalar demo hesapları penceresinde bir kez gösterilir ve sonra bellekten atılır (DD-48).

## 5a. Üretim veri tabanının ilk kurulumu (DD-47)

- Üretim veri tabanında hiç kullanıcı yokken Business'taki `InitialSetupService.CreateInitialAdmin(ad, e-posta, parola)` ilk Admin hesabını (kimlik 1) oluşturur. Veri tabanına yalnızca `IInitialSetupStore.TryAddFirstUser` ile yazılır: boşluk denetimi ve ekleme aynı `BEGIN IMMEDIATE` transaction'ındadır; eş zamanlı ikinci kurulum hiçbir şey yazmaz, ekleme hatası geri alınır.
- Parola kaynak kodda yoktur; kullanıcı girer, `PasswordHasher` ile özetlenir. Kurulum için denetim kaydı yazılmaz (henüz kayıtlı aktör yoktur; sahte aktör kimliği üretilmez).
- `InitialSetupService.GetStatus()`: `SetupRequired` (kullanıcı yok), `Ready` (aktif Admin var), `RecoveryRequired` (kullanıcı var, aktif Admin yok). `RecoveryRequired` durumunda kurulum açılmaz ve yönetici kendiliğinden oluşturulmaz; öngörülen yöntem yedekten geri yüklemedir (§8).
- İlk yöneticinin parolası da ortak parola kuralına uyar: en az 15 Unicode kod noktası, en çok 128 UTF-16 kod birimi (DD-49).

## 5b. Diğer hesapların oluşturulması (DD-49)

- İlk kurulumdan sonra bütün hesapları aktif bir Admin oluşturur (`UserManagementService.CreateUser`; arayüzde Kullanıcılar → Yeni kullanıcı). Halka açık kayıt yoktur.
- Hesap ve `User`/`Create` denetim olayı tek `Write` iş biriminde yazılır; herhangi bir yazım veya commit hatasında hiçbir kayıt kalmaz.
- Bağışçı ve alıcı kurum hesapları kurum adı, adres ve X/Y konumu ile oluşturulur; ayrı bir kurum tablosu yoktur.
- Başlangıç parolasını Admin girer ve kullanıcıya yazılım dışında iletir; parola değiştirme veya sıfırlama işlevi yoktur.
- Demo veri tabanında ilk kurulum reddedilir; demo hesapları §5'teki gibi oluşturulur.

## 6. Testler

`dotnet test FoodCycle.slnx --filter "Depo=SQLite"` yalnızca gerçek SQLite testlerini çalıştırır. Faz 4 kapanışında 215 test vardı (toplam 2625/2625); 17.12.2026 itibarıyla 252 testti (toplam 2901/2901, `ed439ee`); 18.12.2026 itibarıyla 256 testtir (toplam 2926/2926, `2d80f19`). Kapsam ve sonuçlar `SRS.md` §9.5 ve `KABUL_MATRISI.md` içindedir. Aşağıdaki sayılar 18.12.2026 durumudur.

| Sınıf | Test | Kanıtladığı |
|---|---|---|
| Sözleşme testlerinin SQLite karşılıkları | 106 | Altı repository ve iş birimi, sahte depoyla aynı sözleşmeyi gerçek dosyada sağlar |
| `SqliteSchemaTests` | 40 | Şema sürümü, tablolar, indeksler, FK, CHECK, STRICT'in reddettiği ve izin verdiği dönüşümler, denetim kaydı tetikleyicileri, dosya türü ve yabancı dosya koruması |
| `SqlitePersistenceTests` | 45 | `decimal` ve UTC gidiş-dönüşü, her tahsis durumu, yeniden açınca kalıcılık, bozuk satırın `RebuildException` ile reddi, e-posta anahtarı |
| `SqliteConcurrencyTests` | 24 | Aynı dosyaya ayrı bağlantılarla (iki eşleştirmenin her iki yönde zorlanan yürütme sırası dahil, AT-32): yazıcı serileştirmesi, kilit ve zaman aşımı (`StoreBusyException`), iki eşleştirmenin aynı stokta yarışı, Expire–Accept ve Expire–PickUp yarışı, eş zamanlı pasifleştirme, yeniden deneme sonrası bütünlük |
| `SqliteServiceIntegrationTests` | 20 | Sorun kaydından sonra normal akışla teslim (AT-39 (b)); Gerçek servisler + SQLite: AT-01 zinciri ve yeniden açma, denetim kaydı ve commit hatasında tam geri alma, başarısız commit sonrası kilidin bırakılması, demo hesapları; F3-10 denetiminde eklenen iptal, teslim onayı + talep kapanışı, başarısız teslim kapatma ve gönüllü adımlarının (üstlenme, teslim alma, bırakma) geri alınması |
| `SqliteInitialSetupTests` | 7 | İlk yönetici kurulumu yalnızca boş üretim veri tabanında, tek yazma transaction'ında (DD-47) |
| `SqliteQueryIntegrationTests` | 3 | Bağış, talep ve rapor listelerinde tahsis işaretleri (FR-07, AT-25); Rol kapsamlı tahsis ve görev listeleri, adres görünürlüğü (DD-49), "süresi doldu, işlenmedi" işareti ve listelemenin veri tabanını değiştirmemesi (AT-25) |
| `SqliteUserCreationTests` | 5 | Admin'in hesap oluşturması, yeniden açınca giriş, büyük/küçük harf duyarsız aynı e-postanın reddi, denetim kaydı yazılamazsa hesabın kalıcı olmaması (DD-49) |
| `SqliteReportingTests` | 6 | AT-28: rol kapsamlı raporlar ve raporun veri tabanını değiştirmemesi (DD-50) |

**Eşzamanlılık testlerinin sınırı:** testler tek süreçte, aynı dosyaya bağlı ayrı bağlantılar ve iş parçacıklarıyla çalışır. Kanıtlanan, SQLite yazma kilidinin (`BEGIN IMMEDIATE`) okuma–hesaplama–yazma sırasını serileştirdiği ve ikinci işlemin birincinin commit ettiği veriyi gördüğüdür. Farklı uygulama süreçleri ve ağ sürücüsü sınanmamıştır.

**Kasıtlı hata denemesi:** geçici bir kopyada SQLite katmanına 21 mutasyon uygulanmıştır. 19'u testlerle yakalanmıştır; bunların ikisi (sayısal enum metninin kabulü; `Dispose` edilmeden başarısız commit sonrası kilit) ilk denemede yakalanmamış, eklenen testlerle kapatılmıştır. İki mutasyon eşdeğerdir: bağlantı dizgesinde FK'nın kapatılması (FK ayrıca `PRAGMA` ile açılıp doğrulanır) ve UTC tür denetiminin kaldırılması (28 karakter uzunluk denetimi UTC dışı biçimi zaten reddeder).

## 7. Açık konular

- Denetimli bir çevrimdışı yönetici kurtarma aracı yoktur (DD-49); kurtarma §8'deki yedekten geri yükleme ile yapılır. Otomatik yedekleme yoktur; yedekleme düzeni işletenin sorumluluğundadır.
- Arayüzün veri deposunu kuracağı bileşim noktası ayrı bir başlatma projesidir (AppHost, DD-47); Faz 5'te kodlanmıştır (`FoodCycle.AppHost`, DD-48). Çalıştırma: `FoodCycle.AppHost.exe` (üretim), `--demo` (demo veri tabanı), `--database <tam yol>` (belirli dosya).
- Ağ sürücüsü üzerindeki dosya ve farklı süreçlerden eşzamanlı erişim ayrıca sınanmamıştır (testler aynı süreçte ayrı bağlantılar kullanır).
- Okunamayan veya SQLite olmayan bir dosya açılırken oluşan `SqliteException`, AppHost tarafından sabit Türkçe iletiye çevrilir; dosya değiştirilmez ve teknik ayrıntı teşhis kaydına yazılır (son teknik denetim, `28185fd`; `StartupTests`). Önceki sürümde bu istisna yakalanmıyor ve uygulama sonlanıyordu.
- Test ortamı gözlemi: 18.12.2026'da bir `Depo=SQLite` test çalıştırması tamamlanmadan durdurulmuştur. Testlerde süresiz bekleme bulunmamaktadır (her test ayrı geçici dosya, havuzsuz bağlantı, süre sınırlı beklemeler). Sonraki 17 tekrarlı çalıştırmada (paralel, sıralı ve tam takım) olay yeniden üretilememiş, neden belirlenememiştir (`docs/KABUL_MATRISI.md` §0).
- R-11 açıktır: fiziksel teslim alma `PickedUp` olarak kaydedilmeden `Assigned` tahsisin süresi dolarsa tahsis `Expired` olur ve miktar yeniden kullanılabilir görünür. Veri tabanı bu riski kaldırmaz; ilk sürüm yerel akademik demo içindir, gerçek saha kullanımına hazır değildir.
- R-07: 16.12.2026 ilk denetiminde DevExpress kurulu değildi (DD-47); aynı gün deneme lisansıyla giderildi (DD-48).

## 8. Yedekleme ve geri yükleme

Uygulamada yedekleme işlevi yoktur; yedek dosya düzeyinde alınır. Dosya WAL kipinde olduğundan, uygulama açıkken veri `foodcycle.db` yanında `foodcycle.db-wal` dosyasında da bulunabilir.

**Yedek alma**
1. FoodCycle uygulamasını kapatın (bütün pencereler). Son bağlantı kapanınca SQLite bekleyen değişiklikleri ana dosyaya yazar.
2. `%LOCALAPPDATA%\FoodCycle` klasöründeki `foodcycle.db` dosyasını ve varsa aynı adla başlayan `-wal` ve `-shm` dosyalarını birlikte, tarihli bir klasöre kopyalayın.
3. Yedeği başka bir sürücüde veya güvenli bir konumda saklayın. Dosya parola özetleri, kurum adresleri ve işlem geçmişi içerir; yetkisiz kişilerin erişebileceği yere konmamalıdır.

**Geri yükleme** (ör. `RecoveryRequired` durumunda)
1. Uygulamayı kapatın.
2. Mevcut `foodcycle.db` ve varsa `-wal`, `-shm` dosyalarını silmeyin; adlarını değiştirerek (ör. `foodcycle.db.bozuk-2026-12-17`) aynı klasörde bırakın.
3. Yedekteki dosyaları `%LOCALAPPDATA%\FoodCycle` klasörüne özgün adlarıyla kopyalayın.
4. Uygulamayı açın. `SqliteDataStore.Open` şema sürümünü ve dosya türünü doğrular; uyumsuz dosya açılmaz ve değiştirilmez.

Geri yüklenen yedekten sonra yapılmış işlemler kaybolur. Bu prosedür elle sınanmamıştır; uygulamanın kapat-aç sonrası aynı dosyadan aynı veriyi yüklediği otomatik testlerle sınanmıştır.
