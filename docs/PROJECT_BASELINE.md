FOODCYCLE — KİLİTLENMİŞ PROJE PLANI (BASELINE v1.1)
Proje adı: FoodCycle — İhtiyaç Fazlası Gıda Kurtarma ve Akıllı Dağıtım Otomasyonu
Ders: Nesne Tabanlı Programlama
Plan tarihi: 9 Aralık 2026
Belge statüsü: Kapsam ve tasarım hedefleri kilitlendi. v1.1 hazırlanırken kod, Git geçmişi ve test çıktıları bağımsız doğrulanmamıştı; doğrulanmış güncel durum §13'te ve docs/KABUL_MATRISI.md'de.
Önceki sürüm: FoodCycle_PROJECT_BASELINE_v1.0.md (24 Kasım 2026)
0. Nasıl kullanılacak?
Bu belge proje için ortak referanstır ve docs/PROJECT_BASELINE.md konumunda tutulur. Mevcut kod dosyalarını otomatik olarak değiştirmez. Öncelik sırası: (1) hocanın yazılı zorunlu şartları; (2) bu belge; (3) tamamlanmış kod/testlerin fiili durumu. Çelişki olursa önce raporlanır, ardından kontrollü biçimde çözülür.

Faz kilidi: Bir faz, kod yazıldı diye bitmez; kabul ölçütleri çalıştırılır, çıktı görülür ve gerekirse Git commit alınır. Bir sonraki faza geçerken öncekinin kritik gereksinimleri karşılanmış olmalıdır. Özellik ekleme/çıkarma, güvenlik/kural değişikliği, kalıcılık şeması veya proje referanslarının değişmesi gerekçeli değişiklik kaydına tabidir.
1. Ürün tanımı ve problemi
FoodCycle; market, fırın ve restoran gibi bağışçı işletmelerin ihtiyaç fazlası ama kullanıma uygun olarak bildirdikleri gıdaları, ihtiyaç talebi oluşturan yardım kuruluşlarıyla kurallara dayalı şekilde eşleştiren; bağış kalemlerini bir veya birkaç kuruma paylaştıran; kurum onayını ve gönüllü teslimatını izleyen bir Windows masaüstü otomasyonudur.

Çözülen problemler: Gıda israfı; bağış ve talebin birbirini bulamaması; miktarın hatalı dağıtılması; teslimat akışının takip edilememesi; kayıtların dağınık tutulması.

Önemli sınır: Uygulama fiziksel gıdanın güvenli olduğunu belgelendirmez; giriş verileri ve tanımlanmış süreç kuralları üzerinde kontrol yapar. İlk sürüm gerçek lojistik/navigasyon veya yapay zekâ ürünü değildir. “Akıllı” sözcüğü açıklanabilir, kural tabanlı önceliklendirme anlamındadır.
2. Kesin teknoloji ve mevcut proje
Konu	Karar
Dil	C#
Çalışma çatısı	.NET 10 (LTS); SDK 10.0.401 (Faz 0'da doğrulandı)
IDE	Visual Studio 2026 (WinForms Designer); VS Code ikincil olabilir
UI	Windows Forms
UI bileşen kütüphanesi	DevExpress WinForms — hocanın zorunlu şartı; yalnız FoodCycle.UI'de. Lisans ve kesin paket sürümü (.NET 10 uyumu) doğrulanmadı; doğrulanana kadar paket yüklenmez (bkz. §13). Güncelleme (16.12.2026): `DevExpress.Win` 26.1.7, deneme lisansı (DESIGN_DECISIONS DD-48).
Kalıcılık	SQLite
Paket	Microsoft.Data.Sqlite 10.0.15, yalnız DataAccess'te
Test	xUnit
Kaynak kontrol	Git
Çözüm	FoodCycle.slnx
Doğrulanmış güncel durum (Faz 0 denetimi, 9.12.2026; ayrıntı §13): 5 proje, derleme başarılı, .gitignore ve ilk commit mevcut; şablon dosyalar (Class1.cs, UnitTest1.cs, Form1.cs) mevcut; User hiyerarşisi ve testleri yok. v1.1'in bu konudaki bildirimleri doğrulanmış durum olarak kullanılmaz. Mevcut dosyalar silinmeyecek veya üzerine yazılmayacak; değişikliklerden önce yerel depo denetlenir.
2.1 Proje/katman ayrımı
Proje	Sorumluluk
FoodCycle.Entities	Kullanıcılar, gıda türleri, bağış, ürün kalemi, ihtiyaç, tahsis, teslimat gibi modeller; değer nesneleri, durum türleri ve nesne bütünlüğü
FoodCycle.Business	Kullanım senaryoları, uygunluk, eşleştirme, stok tahsisi, yetki ve durum geçiş koordinasyonu
FoodCycle.DataAccess	SQLite şema, repository/veri erişimi, işlemsel (transaction) tutarlılık
FoodCycle.UI	WinForms ekranları, form doğrulaması, kullanıcının işlemleri ve gösterim
FoodCycle.Tests	Birim, veri erişimi ve bütünleşme testleri
Tasarlanan referans zinciri: UI → Business → DataAccess → Entities. Bununla birlikte Business'ın Entities tiplerine doğrudan referansı gerekebilir. Katmanlar tek yönlü olacak, döngüsel referans olmayacak, UI koduna SQL gömülmeyecek. Repository soyutlamalarının tam konumu mevcut projeyle denetlenerek kesinleştirilecek; bu uğurda çalışan katman yapısı sebepsiz yeniden yazılmayacak.
DevExpress bağımlılığı yalnız FoodCycle.UI projesinde bulunur. FoodCycle.Entities, FoodCycle.Business ve FoodCycle.DataAccess DevExpress'e bağımlı olmaz; iş kuralları arayüz kütüphanesinden bağımsız test edilir.
3. MVP kapsamı ve hariçler
Zorunlu işlevler:
- Donor, Recipient, Volunteer, Admin adlı dört rol; aktif/pasif kullanıcı ve işlem yetkileri.
- Giriş ekranı ve örnek/demo kullanıcı hesapları. İlk sürümde halka açık kayıt, şifre sıfırlama e-postası ve harici kimlik doğrulama yok.
- Çok ürün kalemli bağış oluşturma ve listeleme; pozitif miktar, birim, zaman, saklama/ambalaj girdisi kontrolü.
- Kurumun bir gıda türüne ilişkin ihtiyaç talebi açması; miktar ve öncelik tanımlaması.
- Ürün/ünite uyumu, teslim zamanı, kabul edilebilir saklama koşulları gibi zorunlu filtreler.
- Birden fazla uygun kurum arasında açıklanabilir sıralama; aynı bağışın kontrollü paylaşılması.
- Kurumların teklifleri kabul veya ret etmesi; aktif rezervasyonların yönetimi.
- Gönüllü ataması, teslim alma, kuruma ulaştırma, kurumun teslimatı onaylaması.
- SQLite kalıcılığı ve temel bağış/teslimat/ihtiyaç raporları.
- Olumlu ve olumsuz süreçlerin otomatik testleri.
Kapsam dışı: Mobil/web uygulaması; gerçek GPS/Google Maps/navigasyon; canlı lojistik/kurye takibi; SMS/e-posta bildirimleri; ödeme; yapay zekâ/ML tahmini; çok duraklı rota optimizasyonu; gelişmiş BI/grafikler; gerçek gıda güvenliği sertifikasyonu; farklı bağış türleri (para/giysi/mobilya).

Gıda kapsamı: Unlu mamuller, meyve-sebze, paketli ürünler, süt ürünleri, hazırlanmış yemekler. Ürün türlerine göre farklı giriş/denetim davranışı gerekir; ürünün güvenliği yazılım tarafından garanti edilmez. İlk sürümde sıcak muhafaza gerektiren hazır yemeklerin dağıtımı desteklenmez (bkz. §13, DESIGN_DECISIONS DD-25). Her kategori için gereksiz alt sınıf açılmayacak; ayrışan Validate davranışı varsa alt sınıf oluşturulacak.
4. Roller, izinler ve gösterim
İşlem	Donor	Recipient	Volunteer	Admin
Kendi bağışını oluştur/izle	✓	–	–	Görüntüle/denetle
Kendi ihtiyaç talebini oluştur/izle	–	✓	–	Görüntüle/denetle
Kendi önerisini kabul/ret et	–	✓	–	Denetle
Açık teslimat görevini üstlen	–	–	✓	Denetle
Teslim alındı/ulaştırıldı bildir	–	–	✓	Denetle
Kurum teslimini onayla	–	✓	–	Denetle
Kullanıcı/kurum onay ve etkinlik yönetimi	–	–	–	✓
Sistem istatistiklerini görüntüle	Kendi kayıtları	Kendi kayıtları	Kendi görevleri	Genel
Admin teknik olarak her iş kuralını atlayamaz; örneğin negatif miktarlı bağış veya geçersiz teslimat durumu yine reddedilir. Pasif (IsActive=false) kullanıcı işlem başlatamaz. Menü görünürlüğü tek başına yetki kontrolü sayılmaz; Business seviyesinde de kontrol yapılır.

Kullanıcı hiyerarşisi: User (abstract) → OrganizationUser (abstract) → Donor/Recipient; ayrıca Volunteer ve Admin, ortak Location, UserRole, Permission, CanPerform(). Faz 0 denetiminde bu sınıflar kodda bulunmadı; Faz 2'de yazılacaktır (§13).
5. Alan modeli ve sorumluluk sınırları
Sınıf / tip	Esas görevi ve sınırı
User (abstract)	Kimlik, ad, hesap bilgileri, aktiflik, ortak yetki sözleşmesi
OrganizationUser (abstract)	Kurum bilgisi, adres ve örnek Location
Donor	Bağışçıya özgü izin/davranış
Recipient	Kuruma özgü izin/davranış
Volunteer	Gönüllü izin/davranışı
Admin	Açıkça tanımlanmış yönetici izinleri
Location	X/Y koordinatlarından düzlemsel mesafe; gerçek km/seyahat zamanı değildir
FoodProduct (abstract)	Gıda kategorisinin davranışı, ör. Validate(...) sözleşmesi
BakeryProduct, DairyProduct vb.	Sadece farklı denetim gerektiren türler; polymorphism
Donation	Bağışçıya bağlı üst işlem kaydı; birden çok ürün kalemi içerir
DonationItem	Tek kalem: ürün, adı, miktar, birim, son kullanma/teslim zamanı, saklama/ambalaj bilgisi
NeedRequest	Kurumun bir ürün/kategori ihtiyacı, talep miktarı ve öncelik; açık/kapalı durumu
Allocation	Tek kalemden tek ihtiyaca ayrılan miktar ve tahsisin yaşam döngüsü
Delivery	Bir tahsise ilişkin gönüllü, görevlendirme, alım/ulaştırma zamanları ve işlem geçmişi; tahsisle çelişen ikinci durum kaynağı oluşturmaz
MatchingEngine	Uygunluk filtresi, sıralama ve önerilen miktarların oluşturulması
IEligibilityRule, IRankingRule	Eleme ve önceliklendirme sözleşmelerini birbirinden ayıran interface'ler (kod tasarımında mevcut yapıyla uyarlanabilir)
ReportService	Temel raporlar; entegrasyon fazında
FoodProduct ile DonationItem aynı miktarı, tarihi ve saklama bilgilerini ayrı ana veri kaynakları olarak tutmayacak. Ürün kategorisinin kuralı FoodProductta, somut bağış satırının değişken özellikleri DonationItemta bulunur. Yukarıdaki BakeryProduct/DairyProduct adları örnektir; somut alt sınıflar §13'teki kayıtla belirlenmiştir (StandardFoodProduct, ControlledStorageFoodProduct). Doğrulamanın imzası, gereksinime göre Validate(DonationItem) veya uygun giriş bağlamı olabilir.

MatchResult ayrı kalıcı varlık olarak zorunlu değildir. Eşleştirme motoru önce geçici adayları hesaplar; kayıt altına alınan rezervasyon Allocation olur. Geçici öneri ile tahsis edilmiş miktar karıştırılmaz.
5.1 İlişkiler
- Bir Donor → çok sayıda Donation.
- Bir Donation → bir veya daha fazla DonationItem.
- Bir Recipient → çok sayıda NeedRequest.
- Bir DonationItem → sıfır veya daha fazla Allocation.
- Bir NeedRequest → sıfır veya daha fazla Allocation.
- Her Allocation → bir kalem + bir talep; sürece girince bir Delivery kaydıyla ilişkilendirilebilir.
- Her Delivery → en fazla bir atanmış gönüllü; ilk sürümde bir tahsis = ayrı teslimat görevi varsayılır.
6. İş kuralları (BR)
BR-01 Bağış ve ihtiyaç miktarları pozitif olmalı; birim (adet, kg, paket gibi) kaydedilir. İlk sürümde otomatik kg/adet dönüşümü yapılmaz.
BR-02 Zorunlu alanları, uygun zaman penceresi veya ürün bilgileri eksik olan bağış eşleştirmeye çıkmaz.
BR-03 Tarihi/süre sınırı geçmiş ürünler yeni tahsise açık değildir; tarih kontrolü teslimat öncesinde de yapılır.
BR-04 Kategori/ürün ve birim uyumsuzluğu öneriyi eler; puan yükselterek eleme aşılamaz.
BR-05 Gıda saklama/ambalaj koşulları uyumlu değilse tahsis önerilmez; uygulama fiziksel güvenliği garanti etmez.
BR-06 Her DonationItem için toplam_aktif_rezervasyon + toplam_teslim_onaylı + toplam_teslimat_başarısız (DeliveryFailed) ≤ toplam_bağışlanan değişmezi sağlanır.
BR-07 Kullanılabilir = Toplam bağış - Aktif rezervasyon - Tamamlanmış teslimat - Teslimat başarısız (DeliveryFailed). Kalan miktar kontrolsüz, bağımsız ikinci sayı olarak güncellenmez. Miktarı serbest bırakan durumlar yalnızca Rejected, Cancelled ve Expired olarak açıkça tanımlıdır; tanımlı olmayan her durum miktarı tüketilmiş sayar.
BR-08 NeedRequest için karşılanmamış ihtiyaç Talep - Onaylanmış teslimat; yeni tahsise açık kapasite bundan aktif bekleyen tahsisleri de düşer. Böylece bir kurumun ihtiyacı aşırı rezerve edilmez.
BR-09 Her Allocation tek bağış kalemi ve tek ihtiyaç talebiyle eşleşir; kısmi tahsis yapılabilir.
BR-10 Proposed durumundaki tahsis, miktarı geçici olarak rezerve eder; kabul edilmeyebilir.
BR-11 Rejected, Cancelled veya (ürün hâlâ uygunsa) Expired tahsis rezervasyonu düşer; aynı miktar iki kez ayrılmaz. Süresi dolmuş ürün yeniden sunulamaz.
BR-12 Teslimat, uygun durum geçişi ve kurum onayı olmadan Delivered olamaz; mükerrer onay reddedilir.
BR-13 Teslimatın kurumca onaylanmasıyla ilgili ihtiyaç karşılanmış sayılır.
BR-14 Birden fazla kalem ve pay farklı aşamalardaysa Donationın genel gösterim durumu hesaplanır; tutarsız, bağımsız değiştirilmiş genel durum tutulmaz.
BR-15 İşlem izni rol, sahiplik ve IsActive ile doğrulanır; sadece butonu gizlemek yeterli değildir.
BR-16 Rezervasyon/kabul/teslim onayı gibi birden fazla tabloyu etkileyen işlemler SQLite transaction ile atomik tamamlanır veya hiç tamamlanmaz.
BR-17 Saklanan parolalar düz metin olmayacak; demo hesapları güvenli parola özetiyle tutulacak ve örnek parolalar gerçek ortamda kullanılmayacak.
BR-18 Her kritik durumda anlaşılır hata/uyarı ve denetlenebilir işlem geçmişi bulunur.
6.1 Allocation durum makinesi
Ana başarılı yol:
Proposed → Accepted → Assigned → PickedUp → AwaitingConfirmation → Delivered
- Proposed → Rejected: kurum reddetti, rezervasyon serbest bırakılır.
- Uygun erken aşamalarda → Cancelled: işlem gerekçeyle iptal edilir; ürün hâlâ uygunsa rezervasyon serbest kalır.
- Ürün/teklif süresi dolduğunda ve fiziksel teslim alınmamışsa → Expired: yeni eşleştirme yapılamaz; ürün uygunluğuna ayrıca bakılır.
- (Açıklama, 10.12.2026, bkz. §13 ve DD-40; kapsam değişikliği değildir) "Teklif süresi" tek bir rezervasyon süresidir (ReservedUntil): eşleştirme anından itibaren 24 saat; Proposed, Accepted ve Assigned durumlarında geçerlidir, kabulde sıfırlanmaz ve uzatılmaz. En erken geçerli son tarih (ReservedUntil veya kalemin son kullanma/teslim tarihi) için nowUtc >= son tarih ise süre dolmuştur. PickedUp ve sonrasında otomatik Expired uygulanmaz. İlk sürüm sınırlaması: Assigned durumunda fiziksel teslim alma PickedUp olarak kaydedilmeden süre dolarsa tahsis Expired olabilir; yazılım fiziksel teslim almayı doğrulamaz.
- PickedUp sonrası iptal/hasar gibi olağan dışı durumlar otomatik geri stok yapmaz; ayrıca işlem hatası olarak yönetilir.
- (Onaylı kapsam değişikliği, 10.12.2026, bkz. §13 ve DD-39; durum geçişi Entities'te kodlanmıştır, Business ve DataAccess uygulaması yoktur) PickedUp veya AwaitingConfirmation aşamasında ilerleyemeyen ve kuruma ulaşmadığı idari olarak değerlendirilen teslimat, yalnızca Admin tarafından, zorunlu gerekçeyle DeliveryFailed terminal durumuna alınabilir (PickedUp → DeliveryFailed, AwaitingConfirmation → DeliveryFailed). Bu durum stok iadesi yapmaz: kalem miktarı tüketilmiş sayılır, talebin açık kapasitesi yeniden açılır, kurumsal onay şartı kaldırılmaz ve Admin kurum adına onay vermez.
- AwaitingConfirmation, gönüllü teslim ettiğini bildirdikten sonra kurumun onayını bekler.
- Delivered terminal durumdur; yeniden teslim edilmeye veya tekrar dağıtıma açılmaz.
Kısa ve anlaşılır bir MVP gerekirse AwaitingConfirmation ara durumu ayrı UI etiketi olarak ele alınabilir, fakat kurumsal onay şartı kaldırılmaz. Sıra dışı geçişler açıkça test edilir.
7. Eşleştirme algoritması — açıklanabilir, deterministik
1. Açık NeedRequest taleplerini ve kullanılabilir DonationItem kalemlerini al.
2. Zorunlu koşulları sırayla kontrol et: ürün/kategori, birim, son tarih/teslim penceresi, ürünün saklama şartları, kurumun kabul kapasitesi, açık kullanıcı/kurum durumu.
3. Uygun adayları öncelik derecesi (yüksek→orta→düşük), ardından X/Y düzlemsel mesafe (yakın→uzak), sonra talep oluşturulma zamanı ve eşitlik durumunda kalıcı ID ile sırala.
4. Her aday için önerilen miktar = min(kalemde kullanılabilir miktar, talebin yeni tahsise açık miktarı) hesapla.
5. Miktar sıfır değilse Proposed tahsis oluştur ve transaction içinde rezervasyonu güncelle.
6. Başarılı tahsislerin gerekçelerini UI'de görünür kıl; sonraki fazlarda puanlama eklenebilir fakat MVP için zorunlu değildir.
IEligibilityRule ve IRankingRule kural eklemeyi kolaylaştıracak; tüm kurallar tek ve karmaşık MatchingEngine sınıfına gömülmeyecektir. Kurgusal koordinat uzaklığına kilometre denmeyecektir, çünkü ölçek belirlenmemiştir. Gerçek GPS/navigasyon yoktur.
8. Veri modeli — ilk hedef tablolar
- Users: ID, ad, e-posta, güvenli parola özeti, rol, aktiflik, gerekli kurum/konum alanları.
- Donations: ID, DonorId, oluşturulma, genel işlem verileri.
- DonationItems: ID, DonationId, ürün türü, ürün adı, TotalQuantity, Unit, ExpiryAt/DeliveryDeadline, saklama/ambalaj bilgileri.
- NeedRequests: ID, RecipientId, ürün türü, RequestedQuantity, Unit, Priority, RequiredBy, durum.
- Allocations: ID, DonationItemId, NeedRequestId, Quantity, Status, CreatedAt, ReservedUntil, son işlem bilgisi.
- Deliveries: ID, AllocationId, VolunteerId (nullable), assigned/picked-up/drop-off/confirmed timestamps.
- AuditEvents (basit): ID, EntityId/Type, Action, ActorId, Timestamp, açıklama.
İlgili foreign key'ler ve CHECK(Quantity > 0) gibi koşullar kullanılır; indeksler ve benzersizlik kısıtları ihtiyaç oldukça eklenir. Ürün türü tanımları ayrı FoodProducts tablosunda tutulabilir ama bu zorunlu değildir: FoodProduct kalıtımının veritabanında ayrı sınıf tablosuna dönüşmesi gerekmiyor. Şema, Entities modeli netleştiğinde sonlandırılır.
9. Ekranlar ve demo
WinForms'ta ekran/modül hedefleri (yedi ayrı Form zorunlu değil): (1) Giriş, (2) role göre ana panel, (3) bağış/kalem yönetimi, (4) ihtiyaç yönetimi, (5) eşleştirme/kurum onayı, (6) gönüllü görev/teslimat, (7) temel rapor ve yönetici kontrolü.

Kabul senaryosu — 30 ekmek: Fırın 30 adet ekmek kaydeder; Aşevi 20, Öğrenci Merkezi 15 adet ister. Uygunluk sağlanırsa deterministik sıralama sonucunda 20 + 10 önerilir; kurumlar kabul eder, gönüllü teslim eder, kurumlar onaylar. Beklenen: toplam onaylı teslim = 30; Aşevi kalan = 0; Öğrenci Merkezi kalan = 5; kullanılabilir ekmek = 0; tekrar dağıtım yapılamaz; uygulama yeniden açılınca kayıtlar aynı kalır.

Olumsuz testler: 0/negatif miktar; geçmiş tarih; yanlış tür/birim; aynı kalemin iki kez tahsisi; ihtiyaç fazlası rezervasyon; ret/iptal; süresi geçmiş teklif; uygunsuz geçiş; ikinci kez teslim; pasif kullanıcı; yetkisiz kullanıcı; bozuk/eksik alanlar; SQLite kaydet-yeniden-aç.
10. Fazlar, çıktılar ve kapanış koşulları
Faz	İçerik ve teslim	Fazı kapatma ölçütü	Mevcut durum (9.12.2026)
0 — Altyapı ve mevcut depo denetimi	.slnx, 5 proje, .NET, referanslar, SQLite paket sürümü, Git, ilk build/test envanteri	dotnet sln ... list, dotnet build, dotnet test, git status/log çıktıları kaydedildi; var olan dosyalar korundu	Tamamlandı; doğrulandı (9.12.2026, §13)
1 — Gereksinim ve UML	SRS, kullanım senaryoları, izin matrisi, sınıf, durum ve akış diyagramları, kabul testleri	BR/FR çelişkileri giderildi; en az sınıf + use-case + durum diyagramı; resmî ders yönergesi varsa uyumlu	Belge ve UML çalışmaları tamamlandı, master'a alındı; hocanın şablonuna uyum bekleniyor
2 — Entities	Önce mevcut User hiyerarşisi/testleri; ardından FoodProduct türleri, Donation/Item, NeedRequest, Allocation, Location	Birim testleri yeşil; miktar değişmezleri ve durumlar sınanıyor; gereksiz kopya alan yok	Temel Entities kapsamıyla tamamlandı (10.12.2026, proje sahibi onayı); Entities'te kullanıcı hiyerarşisi, gıda enum'ları, Donation, DonationItem, NeedRequest, Allocation, Delivery, AuditEvent ve FoodProduct doğrulaması kodlandı; kapsam ve sınırlar: §13 (10.12.2026)
3 — Business	Yetki denetimi, uygunluk kuralları, sıralama motoru, tahsis/iptal, teslimat senaryoları	30 ekmek, ret, çift tahsis, süre, yetki ve durum geçiş testleri yeşil	Devam ediyor: F3-0…F3-7 tamamlandı (15.12.2026); SQLite uygulaması Faz 4'tedir
4 — DataAccess	SQLite şeması, repository, transaction, temel seed/demo kayıtları, veri erişim testleri	Veri kaydı, FK ve transaction testleri; kapat-aç kalıcılığı	Tamamlandı (15.12.2026; DESIGN_DECISIONS DD-46)
5 — UI	Rol bazlı WinForms giriş, ana panel, bağış, ihtiyaç, tahsis, teslimat ve özet ekranlar	UI ile bağıştan kurum onayına kadar akış çalışıyor; UI SQL içermiyor	Bekliyor
6 — Entegrasyon, raporlama ve kalite	Uçtan uca 30 ekmek, olumsuz senaryolar, basit istatistikler, hata yönetimi	Kritik tüm testler yeşil; kalıcılık ve miktar denetimi kanıtlı	Bekliyor
7 — Teslim ve sunum	README, kurulum/çalıştırma rehberi, SRS/UML, rapor, demo verileri, sunum	Temiz ortamda proje açılıp derleniyor; örnek iş akışı gösteriliyor; OOP kararları savunulabiliyor	Bekliyor
Önemli: Fazlar plan sırasıdır. Faz 2'ye ilişkin v1.1 bildirimi doğrulanmamıştır; mevcut kod silinmez. Faz 1'in dokümantasyon ve UML işleri tamamlanmadan Faz 2 “tamamlandı” sayılmaz. Teslim tarihi ve hocanın özel şablonu henüz bilinmediğinden takvim günü uydurulmaz.
11. Versiyonlama ve kalite ölçütleri
- main kararlı dal olsun; büyük işler ayrı feature/... dallarında geliştirilebilir.
- Geliştirme küçük ve test edilebilir parçalarla ilerler.
- dotnet build veya ilgili dotnet test başarısızken iş tamamlanmış sayılmaz.
- Doküman ve testler gerçek kodla uyumlu tutulur.
12. Açık kararlar — proje kapsamını durdurmaz
- Hocanın kesin teslim tarihi, proje bireysel/grup oluşu, rubrik ve rapor/UML şablonu bilinmiyor. Geldiğinde plan bu zorunluluklara uyarlanır.
- Kullanıcı sınıfları ve testleri Faz 0 denetiminde kodda bulunmadı (§13); v1.1'deki hazır oldukları yönündeki bildirim doğrulanmamıştır.
- Repository arayüzlerinin kesin konumu ile SQLite şeması mevcut koda bakıldıktan sonra sonuçlandırılacaktır. (Repository arayüzlerinin konumu DD-41 ile belirlenmiştir, bkz. §13; SQLite şeması Faz 4'te sonuçlandırılacaktır.)
- Araç/derleyici sürümü değişirse ancak uyumluluk sorununda gerekçeli güncelleme yapılır.
- DevExpress WinForms lisans durumu ve .NET 10 ile uyumlu kesin paket sürümü doğrulanmadı. Doğrulanana kadar paket eklenmez (§13, DESIGN_DECISIONS R-07). Güncelleme (16.12.2026): deneme lisansıyla `DevExpress.Win` 26.1.7 eklendi; deneme süresi sınırlıdır (DD-48).
Proje kilidinin anlamı: Kapsam ve başarı ölçütleri sabit; doğrulanmamış mevcut kod “bitmiş” ilan edilmiyor; yapılacak değişiklikler kontrollü ve belgeli.

13. Değişiklik kaydı
- 9.12.2026 — Referans yönü netleştirildi: UI ve Tests de Entities'e doğrudan referans verebilir (mevcut .csproj durumu). Gerekçe: UI, Business'ın döndürdüğü varlıkları göstermek için bu tiplere ihtiyaç duyar. Sınır: UI'de iş kuralı ve SQL yok; UI → DataAccess referansı yok.
- 9.12.2026 — Faz 0 denetimi: .NET 10.0.401, 5 proje, build temiz, son commit 9c804b8. User hiyerarşisi kodda bulunmadı (önceki rapor doğrulanmadı); Tests'te yalnız boş şablon test var. Faz 2'de User hiyerarşisi sıfırdan yazılacak.
- 9.12.2026 — DevExpress WinForms zorunlu UI teknolojisi olarak eklendi (§2, §2.1, §12). Gerekçe: Hocanın kesinleşmiş zorunlu şartı; öncelik sırasında bu belgenin önündedir (§0). Sınır: DevExpress yalnız UI katmanının arayüz teknolojisidir; Entities, Business ve DataAccess ona bağımlı olmaz. Lisans ve paket sürümü doğrulanmadığından hiçbir paket yüklenmedi.
- 9.12.2026 — Faz 1 tasarım kararları: Açık sorular S-01…S-19, docs/DESIGN_DECISIONS.md'de DD-01…DD-19 ile kapatıldı (aktif rezervasyon, Unit enum, Permission listesi, Location, talep ürünü ve saklama koşulu, iptal ve süre aşımı kuralları, Delivery oluşma anı, AuditEvent, PBKDF2 vb.). Gerekçe: Bu belgenin bıraktığı boşlukları kapsamı değiştirmeden tamamlamak. Yeni rol veya modül eklenmedi.
- 9.12.2026 — Depo gerçekleri (Faz 0'da doğrulandı; §2'deki durum paragrafı güncellendi): (1) Temel Git dalı fiilen master'dır; §11'deki "main" ifadesi hedef/öneri olarak kalır, belgelerde fiilî dal master olarak gösterilir. (2) FoodCycle.DataAccess.csproj'da Microsoft.Data.Sqlite sürümü "10.*" (sabitlenmemiş); şu an çözümlenen sürüm 10.0.15. Hedef: 10.0.15'e sabitlemek (izin ve ayrı görevle). (3) Şablon dosyalar hâlâ mevcut: Business/DataAccess/Entities altında Class1.cs, Tests altında UnitTest1.cs, UI altında Form1.cs; v1.1'deki "Class1.cs dosyaları silindi" bildirimi doğrulanmadı.
- 9.12.2026 — Faz 1 alan modeli kararları (docs/DESIGN_DECISIONS.md DD-21…DD-24): (1) StorageCondition = Ambient/Chilled/Frozen, kalem–talep uyumu birebir eşitlik; DonationItem'a IsShelfStable (bağışçı beyanı) eklendi, süt ürünü ve hazırlanmış yemekte Ambient yalnızca IsShelfStable ile geçerli; yazılım beyanı doğrulamaz, gıda güvenliğini garanti etmez. (2) Ürün eşitliği = aynı kategori + tr-TR ile normalize edilmiş ürün adı; ürün kataloğu yok. (3) Bağışın genel durumu hesaplanır (BR-14): Open, InProgress, PartiallyDelivered, Completed, Closed. (4) Süre aşımı ayrı, atomik Business işlemi (ExpireOverdueAllocations); listeleme salt okunur; yeni Admin komutu/izni yok. Gerekçe: §5, §6 ve §7'nin bıraktığı boşlukları kapsamı genişletmeden doldurmak. Baseline kuralları (BR-01…BR-18, §6.1 durum makinesi) değişmedi; yeni durum, geçiş veya izin eklenmedi. Açık: PickedUp/AwaitingConfirmation'da takılan tahsisin süresiz açık kalma riski (R-04) Faz 3 öncesinde çözülmesi gereken tasarım konusu olarak kaydedildi; çözüm bu belgede benimsenmedi.
- 9.12.2026 — Faz 1, kapsam daraltması (DESIGN_DECISIONS DD-25, R-09 kapandı): İlk sürümde sıcak muhafaza gerektiren hazır yemeklerin dağıtımı desteklenmez. Hazırlanmış yemek kategorisi (§3 gıda kapsamı) korunur; Chilled, Frozen ve bağışçının raf ömürlü olduğunu beyan ettiği uygun Ambient ürünler mevcut doğrulama kurallarıyla (DD-21) değerlendirilir. Gerekçe: Canlı lojistik ve kurye takibi kapsam dışıdır (§3); sıcak muhafaza zaman ve sıcaklık izleme gerektirir. Bu sınır bir gıda güvenliği garantisi değildir: yazılım, sıcak muhafaza gerektiren bir yemeğin yanlış beyan edilmesini tespit edemez ve engelleyemez. Yeni saklama değeri, kural veya izin eklenmedi.
- 9.12.2026 — Faz 1 son denetim düzeltmeleri: (1) DD-23 bağış durumu kalem bazlı koşullarla yeniden ifade edildi; farklı birimler toplanmaz (BR-14); tek birimli bağışlarda sonuçlar öncekiyle aynıdır. (2) DD-26: eşleştirme tek, yazma kilitli bir transaction'dır; kullanılabilir miktar ve açık kapasite tahsisten önce aynı transaction içinde hesaplanır (BR-06, BR-07, BR-08, BR-16'nın eş zamanlı çalışmada sağlanması). (3) R-10 açık konu olarak kaydedildi: beş gıda kategorisinin FoodProduct hiyerarşisinde temsili (§5 ile ilgili; Faz 2'de FoodProduct modeline başlamadan önce karar gerekir). (4) Durum düzeltmesi: v1.1'in güncel olmayan durum bildirimleri düzeltildi. Kapsam, BR-01…BR-18 ve §6.1 durum makinesi değişmedi. R-04 (PickedUp sonrası takılan tahsis) açıktır ve Faz 3 öncesinde çözülmelidir.
- 9.12.2026 — Faz 1 son tasarım kararları (DESIGN_DECISIONS DD-27, DD-28; R-10 kapandı): (1) §5 `FoodProduct` soyut kalır; somut sınıflar `StandardFoodProduct` (unlu mamuller, meyve-sebze, paketli ürünler) ve `ControlledStorageFoodProduct` (süt ürünleri, hazırlanmış yemekler) olarak belirlendi; beş kategori `FoodCategory` enum'u ile temsil edilir; kategori ile uyumsuz tipte nesne oluşturulamaz; kategori başına ayrı alt sınıf, yeni tablo veya ekran eklenmedi. §5'teki `BakeryProduct`/`DairyProduct` adları örnek olarak kalır. Gerekçe: §3 ve §5'teki "gereksiz alt sınıf açılmayacak" ilkesi. (2) BR-02/BR-03 için zaman kuralı: son kullanma ve son teslim zamanı alanlarından en az biri dolu olmalı; yalnızca üretim tarihi yeterli değildir; dolu alanlar geçmemiş olmalıdır. Kapsam, BR-01…BR-18 ve §6.1 durum makinesi değişmedi. R-04 açıktır.

- 9.12.2026 — Faz 2 / Adım 3D, kod–belge uyumu (DESIGN_DECISIONS DD-29…DD-33): Faz 2'de yazılan Entities kodu SRS ve UML ile hizalandı. (1) §5'teki `FoodProduct.Validate(...)` sözleşmesi ("uygun giriş bağlamı") gerçekleştirildi: `Validate(DonationItem, DateTime nowUtc) : ValidationResult` şablon metodu ve `protected abstract ValidateStorage` kancası, `FoodProduct.For`, `FoodProduct.ValidateItem`; yeni tipler `ValidationResult` ve `ValidationError`. (2) DD-28 zaman kuralının UTC ayrıntısı (DD-30). (3) `DonationItem` taslak modeli, null yapılabilir seçimler ve `Category` alanı; `User` kimlik kuralı, `Activate()`/`Deactivate()` ve salt okunur `PasswordHash`; `Location` ad alanı (DD-31…DD-33). Kapsam, BR-01…BR-18 ve §6.1 durum makinesi değişmedi. Hiçbir kabul testi uçtan uca çalıştırılmamıştır; mevcut birim testleri yalnızca Entities katmanını kapsar (SRS §9.5). R-04 açıktır ve Faz 3 öncesinde çözülmelidir.

- 9.12.2026 — Faz 2 / Adım 4C, Donation (DESIGN_DECISIONS DD-34): §5 ve §5.1'deki Donation–DonationItem ilişkisi kodda gerçekleştirilmiştir. Donation bağışçıyı `DonorId` ile ve UTC oluşturulma zamanını `CreatedAt` ile taşır; kalem koleksiyonu salt okunurdur; `Donation.Id` ile `DonationItem.DonationId` eşleşmesi ekleme sırasında denetlenir. "Bir veya daha fazla kalem" kuralı kalıcı kayıt için geçerlidir ve Business katmanında denetlenecektir; taslak bağış kalemsiz olabilir. Genel durum hesabı (BR-14) Allocation ile birlikte ele alınacaktır. Kapsam, BR-01…BR-18 ve §6.1 durum makinesi değişmemiştir. R-04 açıktır ve Faz 3 öncesinde çözülmelidir.

- 9.12.2026 — Faz 2 / Adım 5C, NeedRequest (DESIGN_DECISIONS DD-35): §5 ve §8'deki NeedRequest, Priority ve durum kavramları kodda gerçekleştirilmiştir. Talep düzenlenebilir bir taslaktır; kullanıcı girdisi `Validate()` ile doğrulanır; `RequiredBy` boşsa veya UTC değilse alan hatası verilir; geçmiş bir `RequiredBy` değerini reddeden kural tanımlanmamıştır. `Close()` yalnızca durum geçişini sağlar; DD-14 kapsamındaki otomatik kapanma, karşılanmamış miktar ve açık kapasite (BR-08) hesapları `Allocation` ve `Delivery` ile birlikte ele alınacaktır. Kapsam, BR-01…BR-18 ve §6.1 durum makinesi değişmemiştir. R-04 açıktır ve Faz 3 öncesinde çözülmelidir.

- 9.12.2026 — Faz 2 / Adım 6C, Allocation (DESIGN_DECISIONS DD-36): §5, §5.1 ve §6.1'deki Allocation sınıfı ve durum makinesi kodda gerçekleştirilmiştir: dokuz durum, on iki izinli geçiş, dört terminal durum ve aktif rezervasyon durumları §6.1 ile aynıdır. Allocation yalnızca yapısal bütünlüğü ve izinli durum geçişlerini yönetir; BR-06…BR-13 kapsamındaki rezervasyon ve kapasite hesapları, yetki, süre aşımı değerlendirmesi, Delivery, işlem geçmişi ve transaction Business ve DataAccess katmanlarında ele alınacaktır. Kapsam, BR-01…BR-18 ve §6.1 hükümleri değişmemiştir. R-04 açıktır; PickedUp sonrası olağan dışı durumlar için çözüm uygulanmamıştır ve çözüm Faz 3 öncesinde kararlaştırılmalıdır.

- 9.12.2026 — Faz 2 / Adım 7C, Delivery (DESIGN_DECISIONS DD-37): §5, §5.1 ve §8'deki Delivery sınıfı kodda gerçekleştirilmiştir: gönüllü (en fazla bir) ve atama, alım, ulaştırma ve onay zamanları; tahsisle çelişen ikinci bir durum kaynağı yoktur ve tahsisin durumu yalnızca Allocation.Status'tan okunur (§5). Delivery yalnızca yapısal bütünlüğü ve işlem sırasını yönetir; Allocation ile birlikte güncelleme, yetki ve sahiplik, süre aşımı, işlem geçmişi ve transaction Business ve DataAccess katmanlarında ele alınacaktır. Zaman değerleri arasında kronolojik bir kural belgelerde tanımlı olmadığından uygulanmamıştır. Kapsam, BR-01…BR-18 ve §6.1 hükümleri değişmemiştir. R-04 açıktır ve Faz 3 öncesinde çözülmelidir.

- 9.12.2026 — Faz 2 / Adım 8C, AuditEvent (DESIGN_DECISIONS DD-38): §8'deki AuditEvents kaydı (varlık türü ve kimliği, işlem, işlemi yapan, zaman, açıklama) kodda değişmez bir yapısal kayıt olarak gerçekleştirilmiştir; işlemi yapan her zaman bir kullanıcı kimliğidir. Olayların oluşturulması, asıl işlemle aynı transaction içinde kalıcılaştırılması (BR-16, BR-18) ve veritabanı satırlarının korunması Business ve DataAccess katmanlarında ele alınacaktır. `matching-sequence.puml` adım 5'te teslim alma ve bırakma için transaction gösterimi, BR-16 gereği diğer adımlarla aynı biçimde tamamlanmıştır. Kapsam, BR-01…BR-18 ve §6.1 hükümleri değişmemiştir. R-04 açıktır ve Faz 3 öncesinde çözülmelidir.

- 10.12.2026 — Faz 2 kapanışı: Faz 2, temel Entities kapsamıyla tamamlanmıştır (kapanış denetimi ve proje sahibi onayı; son doğrulanan HEAD d9a4cc6; 930/930 birim testi). §10'daki "miktar değişmezleri ve durumlar sınanıyor" ölçütü Entities düzeyinde karşılanmıştır: pozitif miktar kuralları, birim–miktar doğrulamaları, tekil nesne değişmezleri, Allocation durum geçişleri ve temel kimlik kuralları. Birden fazla Allocation üzerinden aktif rezervasyon toplamı, DonationItem.AvailableQuantity, NeedRequest.UnmetQuantity ve OpenCapacity, BR-06'nın kayıtlar arası toplam miktar bütünlüğü ve eş zamanlı tahsislerde kapasite koruması henüz uygulanmamıştır; bunlar Faz 3 (Business) ve Faz 4 (DataAccess) sorumluluğundadır. Birim testlerinin geçmesi, uçtan uca kabul testlerinin tamamlandığı anlamına gelmez. Faz 3 henüz başlamamıştır; feature/faz-2 dalı master ile birleştirilmemiştir. R-04 ve R-01 açıktır ve Faz 3 öncesinde karara bağlanmalıdır. Kapsam, BR-01…BR-18 ve §6.1 hükümleri değişmemiştir.

- 10.12.2026 — R-04 onaylı kapsam değişikliği (DESIGN_DECISIONS DD-39; proje sahibi onayı, R-04 karar raporu): (1) §6.1: AllocationStatus'a DeliveryFailed adlı terminal durum ve PickedUp → DeliveryFailed ile AwaitingConfirmation → DeliveryFailed geçişleri eklenir; hedef 10 durum, 14 izinli geçiş, 5 terminal durum; mevcut dokuz durumun sırası ve değerleri korunur, yeni durum sona eklenir; Cancel ve Expire yasakları değişmez. (2) BR-06 önceki metni: "Her DonationItem için toplam_aktif_rezervasyon + toplam_teslim_onaylı ≤ toplam_bağışlanan değişmezi sağlanır." Yeni metin §6 içindedir (toplam_teslimat_başarısız terimi eklendi). (3) BR-07 önceki metni: "Kullanılabilir = Toplam bağış - Aktif rezervasyon - Tamamlanmış teslimat. Kalan miktar kontrolsüz, bağımsız ikinci sayı olarak güncellenmez." Yeni metin §6 içindedir (Teslimat başarısız terimi ve güvenli varsayılan ilke eklendi). BR-08, BR-11, BR-12 ve BR-13 değişmemiştir: DeliveryFailed talep için karşılanmış miktar sayılmaz ve açık kapasiteden düşülmez. (4) Gerekçe: PickedUp veya AwaitingConfirmation aşamasında ilerleyemeyen teslimatın talebin açık kapasitesini süresiz düşük tutması ve bağışı süresiz InProgress bırakması (R-04). (5) Etki: yeni izin CloseFailedDelivery (Admin), DD-09 matrisi, DD-23 kalem hesabı, SRS FR-28 ve AT-36…AT-39, UC-18 ve UC-19, UML tasarım hedefleri. (6) Durum: yalnızca belge kararıdır; AllocationStatus, Allocation, Permission, Admin kodu ve testler henüz değişmemiştir; Business ve DataAccess uygulaması Faz 3–4'tedir. R-04 teknik olarak tamamlanmış sayılmaz. R-01 bu kayıtla ilgili değildir ve açıktır.
- 10.12.2026 — R-04 / Adım 2 ve Adım 3, Entities uygulama durumu (DESIGN_DECISIONS DD-39; yeni kapsam değişikliği değildir): Önceki kayıttaki onaylı değişikliğin Entities karşılığı kodlanmıştır (commit 5b1302b): AllocationStatus.DeliveryFailed (değer 9, sonda), Allocation.FailDelivery() (yalnızca PickedUp ve AwaitingConfirmation kaynaklı), Permission.CloseFailedDelivery (değer 15) ve Admin izin kümesi; Admin'e ConfirmDelivery izni verilmemiştir. Kodlanmış model 10 durum, 9 geçiş metodu, 14 izinli geçiş ve 5 terminal durumdur; birim testleri 984/984 geçmektedir (birim testleridir; uçtan uca kabul testlerinin tamamlandığı anlamına gelmez). Henüz uygulanmamış olanlar: kayıtlar arası A + D + F ≤ toplam_bağışlanan kontrolü (BR-06), kullanılabilir stok ve açık kapasite hesapları (BR-07, BR-08), Admin yetki denetimi, zorunlu gerekçe doğrulaması, ayrı AuditEvent ve transaction (Business, Faz 3) ile kalıcılık (DataAccess, Faz 4). R-04 teknik olarak tamamlanmış sayılmaz. R-01 açıktır; Faz 3 başlamamıştır.
- 10.12.2026 — R-01 mimari karar kaydı (DESIGN_DECISIONS DD-40; proje sahibi onayı, R-01 karar raporu; yeni kapsam değişikliği değildir): §6.1'deki "ürün/teklif süresi" ve DD-03/DD-24'teki Expired kuralları değişmeden, açık kalan değer ve kapsam belirlenmiştir: tek ReservedUntil alanı, 24 saat, CreatedAt (eşleştirmenin tek nowUtc değeri) + 24 saat, Proposed/Accepted/Assigned için geçerli, kabulde sıfırlanmaz, ilk sürümde uzatma yok; PickedUp ve sonrasında otomatik Expired yok; etkin son tarih en erken geçerli son tarih ve nowUtc >= son tarih ise dolmuş; istek başına tek nowUtc (Faz 3'te System.TimeProvider); yarışta tek geçerli sonuç. Entities için yeni alan veya metot gerekmez. İlk sürüm sınırlaması (DD-40, R-11): Assigned'da fiziksel alım PickedUp olarak kaydedilmeden süre dolarsa tahsis Expired olabilir; yazılım fiziksel teslim almayı doğrulamaz; gerçek kullanım öncesi ek doğrulama gerekir. R-04 ve DD-39 kuralları değişmemiştir. Durum: yalnızca mimari karardır; Business (Faz 3) ve DataAccess (Faz 4) uygulaması yoktur; R-04'ün Business ve DataAccess uygulaması da beklemektedir; Faz 3 başlamamıştır.
- 10.12.2026 — Faz 3 mimari ve politika kararları (DESIGN_DECISIONS DD-41, DD-42; proje sahibi onayı, Faz 3 mimari planı; yeni kapsam değişikliği değildir): (1) §12'de açık bırakılan repository arayüzlerinin konumu belirlenmiştir: FoodCycle.DataAccess projesinde Abstractions ad alanı; Business'ın somut SQLite tiplerine bağımlı olmadığı mimari testle doğrulanacaktır. (2) Unit of Work, repository sözleşmesi (Add kalıcı kimlikli yeni örnek döndürür; durum koşullu güncelleme), yeniden kurma yöntemi, saat soyutlaması (System.TimeProvider), AuditEvent sabitleri ve test katmanları (sahte depo testleri veritabanı güvenliğinin kanıtı değildir) DD-41'de kayıtlıdır. (3) §7 sıralamasında yönü belirtilmemiş talep oluşturulma zamanı artan sırada uygulanacaktır (R-08, DD-42 P-1); geçmiş RequiredBy kaydedilmeyecek ve eşleştirmede dışlanacaktır (P-2); kayıt sonrası düzenleme ve silme ilk sürümde yoktur (P-3); RecordProblem yalnızca Admin ve CloseFailedDelivery izniyle yapılır ve başarısız teslimatı kapatmaktan ayrı bir işlemdir (P-5); AwaitingConfirmation kaynaklı kapatma için gerekçe, kurumun teslim almadığını bildirdiğine ilişkin onay ve bilgi kaynağı zorunludur (P-6). Reddedilen teklifin yeniden önerilmesi (P-4), son tarih ve teslim penceresi uygunluğu (P-7) ve Delivery zaman sırası (P-8) ertelenmiştir; R-05 parola güvenliği parametreleri DD-43 ile karara bağlanmıştır. Uygulama, derleme doğrulaması ve performans ölçümü F3-3a aşamasında yapılacaktır. (4) R-11 açık kalır; gerçek kullanım kapısı DD-42'de kayıtlıdır. Durum: yalnızca belge kararıdır; Business (Faz 3) ve DataAccess (Faz 4) uygulaması yoktur; Faz 3 kodlaması başlamamıştır; R-04 ve R-01'in Business ve DataAccess uygulaması beklemektedir.
- 15.12.2026 — Faz 3 / F3-3 uygulama durumu (DESIGN_DECISIONS DD-43; yeni kapsam değişikliği değildir): parola özetleme, denetim olayı fabrikası, giriş doğrulaması ve kullanıcı etkinlik yönetimi Business katmanında kodlanmıştır (5975578, db428ba, eff0f5f, cf83060; 1807/1807 birim testi). SQLite kalıcılığı ve arayüz yoktur.
- 15.12.2026 — Faz 3 / F3-4 uygulama durumu (DESIGN_DECISIONS DD-42; yeni kapsam değişikliği değildir): bağış ve ihtiyaç talebi oluşturma, listeleme ve ayrıntı Business katmanında kodlanmıştır (5c71360; 1971/1971 birim testi). DD-14 gereği elle talep kapatma uygulanmamıştır. SQLite kalıcılığı ve arayüz yoktur.
- 15.12.2026 — Faz 3 / F3-5 uygulama durumu (DESIGN_DECISIONS DD-40; yeni kapsam değişikliği değildir): süresi dolmuş rezervasyonların ayrı, atomik süre aşımı işlemiyle Business katmanında `Expired` yapılması kodlanmıştır (c3b1ef3; 2024/2024 birim testi). Çağrı noktaları eşleştirme ve kabul akışlarıyla (F3-6, F3-7) bağlanacaktır; R-11 açıktır. SQLite kalıcılığı ve arayüz yoktur.
- 15.12.2026 — Faz 3 / F3-6 uygulama durumu (DESIGN_DECISIONS DD-44; yeni kapsam değişikliği değildir): §7'deki eşleştirme algoritması Business katmanında kodlanmıştır (1a96a58; 2176/2176 birim testi). Reddedilmiş kalem–talep ikilisi yeniden önerilmez ve zaman uygunluğu yalnızca modelin taşıdığı alanlarla değerlendirilir (DD-44, P-4 ve P-7). Gerçek SQLite yazma kilidi ve eşzamanlılık güvencesi Faz 4'te sınanacaktır; kullanıcı arayüzü yoktur.
- 15.12.2026 — Faz 3 / F3-7 uygulama durumu (DESIGN_DECISIONS DD-45; yeni kapsam değişikliği değildir): §6.1'deki durum makinesinin kabul, ret, görev üstlenme, teslim alma, bırakma, onay, iptal ve olağan dışı kapatma geçişleri Business katmanında kodlanmıştır (`96c871e`; 2410/2410 birim testi). Teslimat zamanlarının kronolojik doğrulaması DD-45 ile karara bağlanmıştır. R-11 açıktır; gerçek SQLite atomikliği ve eşzamanlılık güvencesi Faz 4'te sınanacaktır; kullanıcı arayüzü yoktur.
- 17.12.2026 — Hesap oluşturma, raporlar ve F3-10 kabul denetimi (DESIGN_DECISIONS DD-49, DD-50; proje sahibi talimatı; yeni kapsam değişikliği değildir): §4'teki kullanıcı ve kurum yönetimi Admin'in hesap oluşturmasıyla tamamlanmıştır (genel kayıt yoktur; ayrı kurum varlığı eklenmemiştir). §3'teki temel raporlar salt okunur olarak uygulanmıştır. Yeni parolalar için en az 15 Unicode kod noktası kuralı eklenmiştir. Kabul durumu `docs/KABUL_MATRISI.md`'dedir (6c37a8c, 85a7211, c403e4b, f6f8efe, ed439ee; 2901/2901 test). Elle GUI denetimi yapılmamıştır; R-11 açıktır.
- 23.12.2026 — Raporun PDF olarak dışa aktarılması (DD-55; proje sahibi talimatı ve ders şablonunun çıktı şartı): §3'teki temel raporların çıktısını genişletir; iş kuralı, yetki ve paket değişikliği yoktur (d04d6de, cde374f; 3038/3038 test).
- 16.12.2026 — Faz 5 arayüz uygulaması (DESIGN_DECISIONS DD-48; yeni kapsam değişikliği değildir): §2'deki DevExpress WinForms şartı deneme lisansıyla `DevExpress.Win` 26.1.7 olarak uygulanmıştır; DevExpress yalnızca `FoodCycle.UI`'dedir. §2.1'deki katman yönü korunarak bileşim noktası ayrı `FoodCycle.AppHost` projesindedir; UI DataAccess'e başvurmaz. Rol ekranları, ilk kurulum ve giriş gerçek Business servisleri ve SQLite ile çalışır; 37 arayüz testi eklenmiştir (2759/2759). Elle GUI denetimi, raporlar (§10 Faz 6) ve kullanıcı/kurum oluşturma kapsamı açıktır.
- 16.12.2026 — Faz 5 durumu (DESIGN_DECISIONS DD-47; yeni kapsam değişikliği değildir): DevExpress kurulu değildir ve lisans doğrulanamamıştır (R-07); arayüz geliştirilmemiştir. DevExpress'ten bağımsız hazırlık olarak güvenli ilk yönetici kurulumu ve salt okunur tahsis, görev ve işlem geçmişi sorguları eklenmiştir (a84763c, 8acb14c; 2722/2722 test). Bileşim noktası olarak ayrı bir başlatma projesi (AppHost) onaylanmıştır.
- 15.12.2026 — Faz 4 uygulama durumu (DESIGN_DECISIONS DD-46; yeni kapsam değişikliği değildir): §8'deki tablolar SQLite şeması olarak, repository'ler ve transaction yönetimi DataAccess katmanında kodlanmıştır (6d85869, 5dd53fa, d244788, 4dc90a1; 2625/2625 test, 215'i gerçek SQLite). Demo hesapları (§9) rastgele parolalarla yalnızca demo veri tabanına eklenir; parola kaynak koda gömülmez. Faz 3 iç planındaki raporlar (F3-9) ve kapanış denetimi (F3-10) açıktır; R-11 ve R-07 açıktır.
