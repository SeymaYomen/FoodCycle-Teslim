# FoodCycle — Gıda Köprüsü

FoodCycle, ihtiyaç fazlası gıdayı bağışçı işletmelerden yardım kuruluşlarına kural tabanlı eşleştirme ile ulaştıran bir Windows masaüstü otomasyonudur. Nesne Tabanlı Programlama dersi projesidir.

Fırın, market ve restoran gibi bağışçılar fazla gıdalarını, yardım kuruluşları ihtiyaçlarını kaydeder. Sistem uygun kayıtları açıklanabilir kurallarla eşleştirir; kurum onayını, gönüllü teslimatını ve teslim onayını izler. Eşleştirme bir yapay zekâ modeli değil, sabit ve sınanabilir kurallardır.

## Roller ve işlevler

| Rol | Yapabildikleri |
|---|---|
| Bağışçı | Bağış ve kalemlerini oluşturur, kendi bağışlarının tahsislerini ve teslimatlarını izler |
| Alıcı kurum | İhtiyaç talebi açar, teklifi kabul veya reddeder, teslimi onaylar |
| Gönüllü | Açık görevi üstlenir, "Teslim aldım" ve "Teslim ettim" kayıtlarını girer |
| Yönetici (Admin) | Kullanıcı hesaplarını yönetir, eşleştirmeyi çalıştırır, sorunlu teslimatı kapatır, işlem geçmişini izler |

Her rolün kendi kapsamında bir "Raporlar" ekranı vardır.

**Örnek akış:** Fırın 30 ekmek bağışlar; Aşevi 20, Öğrenci Merkezi 15 ekmek ister. Sistem 20 + 10 önerir. Kurumlar kabul eder, gönüllü taşır, kurumlar teslimi onaylar. Sonuçta Aşevi'nin karşılanmamış ihtiyacı 0, Öğrenci Merkezi'nin 5 olur. Bu akış otomatik testlerle sınanır.

## Teknolojiler

- C#, .NET 10, Windows Forms
- DevExpress WinForms (`DevExpress.Win` 26.1.7; yalnızca `FoodCycle.UI` projesinde)
- SQLite (`Microsoft.Data.Sqlite` 10.0.15; yalnızca `FoodCycle.DataAccess` projesinde)
- xUnit

## Mimari

```text
FoodCycle.AppHost   (başlatma ve bağımlılıkların kurulması)
        │
        ▼
FoodCycle.UI  →  FoodCycle.Business  →  FoodCycle.DataAccess  →  FoodCycle.Entities
(ekranlar)       (iş kuralları)         (SQLite)                 (alan modeli)
```

| Proje | Görev |
|---|---|
| `FoodCycle.Entities` | Alan modeli: kullanıcı hiyerarşisi, gıda ürünleri, bağış, talep, tahsis durum makinesi, teslimat, denetim kaydı |
| `FoodCycle.Business` | İş kuralları ve servisler: kimlik doğrulama, kullanıcı yönetimi, bağış ve talep, eşleştirme, süre aşımı, tahsis ve teslimat, raporlar |
| `FoodCycle.DataAccess` | Repository ve Unit of Work arayüzleri, SQLite uygulaması |
| `FoodCycle.UI` | DevExpress WinForms ekranları (sınıf kütüphanesi) |
| `FoodCycle.AppHost` | Çalıştırılabilir uygulama ve bileşim noktası |
| `FoodCycle.Tests` | Entities, Business ve SQLite testleri |
| `FoodCycle.UI.Tests` | Arayüz testleri (gerçek SQLite ve gerçek DevExpress denetimleri) |

- Bağımlılık tek yönlüdür. UI, DataAccess'e başvurmaz ve SQL içermez; Business ve UI, Entities tiplerini doğrudan da kullanır. Bu kurallar mimari testlerle denetlenir.
- Business, veriye yalnızca arayüzler üzerinden erişir. Birden çok tabloyu değiştiren işlemler tek transaction içinde yazılır.
- Parolalar düz metin saklanmaz; PBKDF2-HMAC-SHA256 özeti tutulur.

## Nesne yönelimli kavramlar

| Kavram | Koddaki karşılığı |
|---|---|
| Kalıtım | `User` (soyut) → `OrganizationUser` (soyut) → `Donor`, `Recipient`; ayrıca `Volunteer`, `Admin` |
| Polimorfizm | `User.CanPerform` aynı çağrıda role göre farklı `GrantedPermissions` kümesini kullanır; `FoodProduct.ValidateStorage` ürün tipine göre farklı çalışır |
| Kapsülleme | `Allocation` durumu dışarıdan atanamaz; yalnızca `Accept()`, `Assign()`, `Confirm()` gibi geçiş metotlarıyla değişir |
| Soyutlama | `FoodProduct` ve `ModuleBase` soyut sınıfları |
| Arayüz | `IUnitOfWork`, `IPasswordHasher`, `IEligibilityRule`, `IRankingRule` |

## Kurulum ve çalıştırma

Gereksinimler:

- Windows 10 veya 11
- .NET 10 SDK
- nuget.org erişimi (paketler ilk derlemede indirilir)
- Geçerli bir DevExpress lisans anahtarı: `%AppData%\DevExpress\DevExpress_License.txt`. Anahtar DevExpress hesabından alınır; depoya eklenmez. Anahtar bulunamazsa derleme lisans hatasıyla durur. Deneme lisansıyla derleme DX1000 uyarısı verir; bu bir derleme hatası değildir.

**1. Derleme** (çözüm klasöründe):

```powershell
dotnet build FoodCycle.slnx
```

**2. Demo ile açma.** Her çalıştırmada yeni ve ayrı bir demo veri tabanı oluşturur; üretim veri tabanına dokunmaz:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\demo-baslat.ps1
```

İlk açılışta "Demo hesapları" penceresi beş hesabı ve rastgele üretilen parolalarını gösterir. Önceki demoyla devam etmek için komuta `-Devam` eklenir. Adım adım gösterim: `docs/DEMO_SENARYOSU.md`.

**3. Üretim veri tabanıyla açma** (ilk açılışta ilk yönetici hesabı oluşturulur):

```powershell
dotnet run --project FoodCycle.AppHost
```

Veri tabanı `%LOCALAPPDATA%\FoodCycle\foodcycle.db` konumundadır. Diğer seçenekler: `docs/KULLANIM_KILAVUZU.md` §1.

## Testler

```powershell
dotnet test FoodCycle.slnx
```

Son doğrulama (23.12.2026): Release derlemesi 0 hata, 1 uyarı (DX1000); 3042 testin tamamı geçti (`FoodCycle.Tests` 2882, `FoodCycle.UI.Tests` 160). Üç test grubu aynı anda çalıştırıldığında iki uzun senaryo testi önce 60 saniyelik bekleme sınırını aştı; sınır 110 saniyeye çıkarıldıktan sonra aynı yük altında hepsi geçti. DevExpress deneme lisansının "About DevExpress" penceresi açık kalırsa arayüz testleri aralıklı olarak takılabilir; bu durumda ilgili grup yeniden çalıştırılır.

## Belgeler

| Belge | İçerik |
|---|---|
| [Proje raporu (PDF)](docs/FoodCycle_NTP_Raporu_v9_GitHub.pdf) | Dersin proje raporu, v9 |
| `docs/PROJECT_BASELINE.md` | Kapsam, iş kuralları (BR), fazlar |
| `docs/SRS.md` | Gereksinimler (FR, NFR) ve kabul testi tanımları (AT) |
| `docs/use-cases.md` | Kullanım senaryoları |
| `docs/uml` | Kullanım senaryosu, sınıf, durum ve sıra diyagramları (PlantUML) |
| `docs/DESIGN_DECISIONS.md` | Tasarım kararları (DD) ve açık riskler (R) |
| `docs/DATABASE.md` | SQLite şeması, transaction yaklaşımı, yedekleme |
| `docs/KULLANIM_KILAVUZU.md` | Ekranlar, rol akışları, elle denetim listesi |
| `docs/DEMO_SENARYOSU.md` | Gösterim akışı |
| `docs/KABUL_MATRISI.md` | Kabul durumu ve test sonuçları |
| `docs/TESLIM.md` | Teslim içeriği, DevExpress lisans koşulları |

Belgelerde geçen commit kısaltmaları ve dal adları, bu kopyada bulunmayan geliştirme deposuna aittir.

## Bilinen sınırlamalar

- **R-11:** Fiziksel teslim alma sisteme girilmeden rezervasyon süresi (24 saat) dolarsa tahsis "Süresi doldu" olabilir ve aynı miktar yeniden önerilebilir. Uygulama yerel akademik demo içindir; gerçek saha kullanımına hazır değildir.
- Hesapları yalnızca Admin oluşturur; parola değiştirme veya sıfırlama işlevi yoktur (DD-49).
- Aktif yöneticisi kalmamış veri tabanı için kurtarma aracı yoktur; yedekten geri yükleme yapılır (`docs/DATABASE.md` §8).
- Raporlar PDF olarak kaydedilir (DD-55); yazdırma ve Excel çıktısı yoktur.
- Kurulum paketi (setup.exe) yoktur: DevExpress deneme sözleşmesi (§1.4) deneme sürümüyle uygulama oluşturulmasına ve dağıtılmasına izin vermez (`docs/TESLIM.md` §4).
- Arayüz insan tarafından fare ve klavyeyle uçtan uca denetlenmemiştir; denetim listesi (G-01…G-37) `docs/KULLANIM_KILAVUZU.md` §6'dadır.
- DevExpress deneme lisansı süreyle sınırlıdır ve bu lisansla üretilen derleme çıktısı yeniden dağıtılamaz; teslim yalnızca kaynak koddur (`docs/TESLIM.md` §4).
- Veri tabanı dosyasının ağ sürücüsünde tutulması ve birden çok uygulama sürecinden aynı anda kullanılması sınanmamıştır (`docs/DATABASE.md` §7).
- Saklama koşulu ve raf ömrü bağışçı beyanıdır; yazılım gıda güvenliğini doğrulamaz.
