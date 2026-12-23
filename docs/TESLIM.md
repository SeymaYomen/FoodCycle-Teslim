# FoodCycle — Teslim paketi

Bu belge, projenin kaynak kod teslim paketinin içeriğini, derleme ve test yönergelerini, lisans koşullarını ve pakete alınmayan öğeleri tanımlar. Kurumun özel teslim şablonu henüz verilmemiştir; bu belge bir şablonun yerine geçmez ve şablon verildiğinde ona göre uyarlanır.

## 1. Teslim biçimi

Teslim, **kaynak kod kopyasıdır**: geliştirme deposunun `f812707` commit'indeki izlenen dosyalardan, Git geçmişi olmadan üretilmiştir (23.12.2026). Kaynak kod, testler ve UML dosyaları bu commit ile aynıdır; yalnızca üç açıklama satırı değişmiştir. `README.md`, `.gitignore`, bu belge ve diğer belgelerdeki dahili dosya başvuruları teslim için uyarlanmıştır.

Derleme çıktıları, yerel veri tabanları, teşhis kayıtları, test sonuçları ve lisans dosyası kopyada yoktur (§5).

Çalıştırılabilir (derlenmiş) dağıtım bu paketin parçası değildir; gerekçesi §4'tedir.

## 2. Paket içeriği

| Öğe | İçerik |
|---|---|
| `FoodCycle.slnx` | Çözüm dosyası |
| `FoodCycle.Entities` | Alan modeli (kullanıcı hiyerarşisi, gıda ürünleri, bağış, talep, tahsis durum makinesi, teslimat, denetim kaydı) |
| `FoodCycle.Business` | İş kuralları ve servisler |
| `FoodCycle.DataAccess` | Repository ve Unit of Work arayüzleri; SQLite uygulaması; şema kurulumu (`Sqlite/SqliteSchema.cs`, şema sürüm 1, ilk açılışta oluşturulur) |
| `FoodCycle.UI` | DevExpress WinForms ekranları |
| `FoodCycle.AppHost` | Çalıştırılabilir uygulama ve bileşim noktası |
| `FoodCycle.Tests`, `FoodCycle.UI.Tests` | Birim, gerçek SQLite ve arayüz testleri |
| `README.md` | Proje özeti, gereksinimler, komutlar, bilinen sınırlamalar |
| `docs/PROJECT_BASELINE.md` | Kapsam, iş kuralları (BR-01…BR-18), fazlar |
| `docs/SRS.md` | Gereksinimler (FR, NFR) ve kabul testi tanımları (AT) |
| `docs/use-cases.md` | Kullanım senaryoları |
| `docs/DESIGN_DECISIONS.md` | Tasarım kararları (DD) ve açık riskler (R) |
| `docs/DATABASE.md` | SQLite şeması, transaction yaklaşımı, yedekleme ve geri yükleme |
| `docs/KULLANIM_KILAVUZU.md` | Ekranlar, rol akışları, elle arayüz denetim listesi (§6) |
| `docs/KABUL_MATRISI.md` | F3-10 kabul matrisi (FR, NFR, BR, AT); §0 test raporu (derleme ve test çalıştırmaları, giderilen hatalar, SQLite takılma incelemesi) |
| `docs/DEMO_SENARYOSU.md` | Sunum akışı |
| `docs/TESLIM.md` | Bu belge |
| `docs/uml` | Kullanım senaryosu, sınıf, tahsis durum ve eşleştirme sıra diyagramları (PlantUML) |
| `scripts/demo-baslat.ps1` | Uygulamayı ayrı bir demo veri tabanıyla başlatan betik |

NuGet bağımlılıkları paket içinde değildir; ilk derlemede nuget.org'dan geri yüklenir: `DevExpress.Win` 26.1.7 (yalnızca `FoodCycle.UI`), `Microsoft.Data.Sqlite` 10.0.15 (yalnızca `FoodCycle.DataAccess`), xUnit ve test SDK'sı (yalnızca test projeleri).

## 3. Derleme, test ve çalıştırma

Gereksinimler: Windows 10 veya 11; .NET 10 SDK; nuget.org erişimi; geçerli bir DevExpress lisans anahtarı (`%AppData%\DevExpress\DevExpress_License.txt`, DevExpress hesabından alınır). Anahtar bulunmazsa derleme DevExpress lisans hatasıyla durur. Deneme lisansıyla derleme DX1000 uyarısı verir; bu uyarı derleme hatası değildir.

```powershell
dotnet build FoodCycle.slnx
```

```powershell
dotnet test FoodCycle.slnx
```

Seçili test grupları:

```powershell
dotnet test FoodCycle.slnx --filter "Depo=SQLite"
```

```powershell
dotnet test FoodCycle.slnx --filter "FullyQualifiedName~Architecture"
```

```powershell
dotnet test FoodCycle.UI.Tests
```

Arayüz testleri gerçek DevExpress denetimlerini ekran dışı pencerelerde ve gerçek SQLite dosyalarıyla çalıştırır; geçici dosyaları test sonunda siler. Testler `%LOCALAPPDATA%\FoodCycle` altındaki gerçek veri tabanlarını kullanmaz.

Çalıştırma: demo için `docs/DEMO_SENARYOSU.md` §1, diğer seçenekler için `docs/KULLANIM_KILAVUZU.md` §1.

## 4. DevExpress lisansı ve dağıtım

- Uygulama DevExpress WinForms bileşenlerini kullanır (hocanın zorunlu şartı). Proje şu anda **deneme lisansıyla** derlenmektedir. Derleme sırasında verilen DX1000 bildirimi, deneme lisansıyla üretilen çıktının yalnızca değerlendirme amaçlı olduğunu ve yeniden dağıtılamayacağını belirtir.
- Bu nedenle teslim paketine derlenmiş dosya (`bin`, yayımlama klasörü, kurulum paketi) konulmaz. Uygulamayı çalıştırmak isteyen kişi kaynak kodu kendi geçerli DevExpress lisansıyla derler veya sunum proje sahibinin bilgisayarında yapılır.
- Deneme lisansı süreyle sınırlıdır; teslim ve sunum tarihinde geçerli bir lisans bulunması proje sahibinin sorumluluğundadır.
- **Kurulum paketi (setup.exe) hazırlanmamıştır.** DevExpress lisans sözleşmesinin 23.12.2026'da okunan metni (WinForms Controls ve Universal EULA, "December 2026" sürümü) §1.4'te deneme sürümünün yalnızca 30 günlük değerlendirme için kullanılabileceğini, deneme koşullarıyla uygulama oluşturulamayacağını ve dosyaların yeniden dağıtılamayacağını belirtir. Yerel kurulum da bu kapsamda olduğundan yapılmamıştır. Geçerli bir geliştirici veya kurum lisansı sağlandığında paket ayrıca hazırlanabilir. Sözleşmede öğrenci veya eğitim istisnası bulunmamıştır.
- **Açık lisans konusu:** Aynı madde projenin deneme sürümüyle geliştirilmesini de ilgilendirir. DevExpress dersin zorunlu şartı olduğundan, kullanılacak lisans (ör. bölüm lisansı) dersin sorumlusuyla netleştirilmelidir.
- Lisans dosyası ve lisans kimliği depoda, belgelerde ve pakette yer almaz.

## 5. Pakete alınmayan öğeler

| Öğe | Neden | Denetim |
|---|---|---|
| `%AppData%\DevExpress\DevExpress_License.txt` | Kişisel lisans anahtarı | Depo dışındadır; `git ls-files` çıktısında lisans dosyası yoktur |
| `%LOCALAPPDATA%\FoodCycle\*.db` ve `-wal`/`-shm` dosyaları | Gerçek veya demo kullanıcı verisi, parola özetleri | Depo dışındadır; depoda `.db` dosyası yoktur |
| `%LOCALAPPDATA%\FoodCycle\logs` | Teşhis kayıtları (istisna ayrıntısı) | Depo dışındadır; `.gitignore` `[Ll]ogs/` |
| `bin/`, `obj/`, `TestResults/`, `.vs/`, `*.user` | Derleme ve test çıktıları, kişisel IDE ayarları | `.gitignore` |
| Derlenmiş uygulama | DevExpress deneme lisansı yeniden dağıtıma izin vermez | §4 |
| Dahili çalışma notları; kurumun istediği beyan ve formlar | Teknik teslimin parçası değildir | Ayrı tutulur; beyanlar istendiğinde ayrıca sunulur |

Kaynak kodda sabit parola bulunmaz. Demo parolaları çalışma anında rastgele üretilir ve yalnızca özetleri saklanır. Test kodundaki parola dizgeleri, testlerin geçici veri tabanlarında kullandığı sahte değerlerdir.

## 6. Sunum ve elle denetim

- Sunum akışı: `docs/DEMO_SENARYOSU.md`.
- Demo başlatma: `scripts\demo-baslat.ps1` (her çalıştırmada yeni ve ayrı bir demo veri tabanı; `-Devam` ile son demoyla devam, `-Liste` ile önceki demolar; `docs/DEMO_SENARYOSU.md` "Hazırlık").
- Sunum dosyası ve ekran görüntüleri bu kopyada yer almaz.
- Elle arayüz denetimi: `docs/KULLANIM_KILAVUZU.md` §6 (G-01…G-37) ve §6.1 ileti tablosu (İ-01…İ-10). Bu denetim teslim öncesinde insan tarafından yapılmalıdır; henüz yapılmamıştır.
- Kabul durumu ve elle doğrulanacak maddeler: `docs/KABUL_MATRISI.md` §5, §7 ve §8.

## 7. Açık riskler ve sınırlamalar

Teslimle birlikte bilinmesi gereken açık konular `README.md` "Bilinen sınırlamalar" ve `docs/KABUL_MATRISI.md` §8'dedir. Özetle: R-11 açık risktir ve uygulama yerel akademik demo içindir, gerçek saha kullanımına hazır değildir; yönetici kurtarma aracı yoktur ve yedekten geri yükleme elle sınanmamıştır; parola değiştirme, yazdırma ve Excel çıktısı ile kurulum paketi yoktur; elle arayüz denetimi yapılmamıştır.
