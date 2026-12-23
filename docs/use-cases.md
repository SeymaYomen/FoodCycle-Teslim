# FoodCycle — Kullanım Senaryoları

> Kaynak: `docs/PROJECT_BASELINE.md` §3, §4, §6.1, §7; `docs/SRS.md`; `docs/DESIGN_DECISIONS.md`. Diyagram: `docs/uml/use-case-diagram.puml`.
> Biçim: [HOCA ŞABLONU BEKLENİYOR].

Bütün senaryolarda geçerli ortak ön koşul: kullanıcı giriş yapmıştır ve `IsActive = true`'dur. Bu koşul ihlal edilirse ortak hata akışı (H-0) çalışır: işlem Business katmanında reddedilir ve anlaşılır bir mesaj gösterilir (FR-02, FR-03, BR-15).

Süre aşımı işlemi (UC-17) ayrı bir Business işlemidir. Arka planda çalışmaz; yalnızca UC-07, UC-10, UC-11 ve UC-15'in başında, kendi transaction'ında çalışır. Listeleme senaryoları (UC-02, UC-04, UC-06, UC-14) **salt okunurdur** ve UC-17'yi çağırmaz (DD-24).

## Ortak

### UC-01 Giriş yap
- **Aktör:** Donor, Recipient, Volunteer, Admin
- **Ön koşul:** Kullanıcı kaydı vardır; demo hesaplar hazırdır.
- **Ana akış:** 1) Kullanıcı e-posta ve parolasını girer. 2) Sistem parolayı saklanan PBKDF2 özetiyle doğrular (DD-17). 3) Sistem rolüne göre ana paneli açar.
- **Alternatif/hata:** A1) E-posta ya da parola yanlış → hata mesajı, giriş yok. A2) Kullanıcı pasif → hiçbir işlem başlatamaz (BR-15, DD-11).
- **İlgili FR:** FR-01, FR-03, FR-27

### UC-02 İstatistik ve rapor görüntüle
- **Aktör:** Donor, Recipient, Volunteer (kendi kayıtları/görevleri), Admin (genel)
- **Ön koşul:** Giriş yapılmış.
- **Ana akış:** 1) Kullanıcı rapor ekranını açar. 2) Sistem, rolüne göre kapsamı sınırlanmış bağış, teslimat ve ihtiyaç özetini gösterir. İşlem salt okunurdur.
- **Alternatif/hata:** A1) Kullanıcı başkasının kaydını istemeye çalışır → reddedilir (BR-15).
- **İlgili FR:** FR-26, FR-02

## Donor

### UC-03 Bağış oluştur
- **Aktör:** Donor
- **Ön koşul:** Donor aktiftir.
- **Ana akış:** 1) Donor yeni bağış açar. 2) Bir veya daha çok kalem ekler: kategori, ürün adı, miktar, birim (`Adet`/`Kg`/`Paket`), son kullanma/teslim zamanı, saklama koşulu (`Ambient`/`Chilled`/`Frozen`), raf ömürlü beyanı (`IsShelfStable`), ambalaj bilgisi. Saklama koşulu ve `IsShelfStable` bağışçı beyanıdır; yazılım bunları doğrulamaz ve gıda güvenliğini garanti etmez (DD-21). 3) Sistem her kalemi `FoodProduct.ValidateItem(kalem, nowUtc)` ile denetler; bu giriş noktası kalemin `Category` değerine uygun somut `FoodProduct` tipini seçer ve `Validate(DonationItem item, DateTime nowUtc) → ValidationResult` işlemini çalıştırır. Kategori seçilmemişse ortak kurallar yine çalışır ve alan bazlı hatalar birlikte toplanır. `nowUtc` ve kalem tarihleri UTC olmalıdır (DD-29, DD-30). 4) Bağış ve kalemler kaydedilir, işlem geçmişine yazılır.
- **Alternatif/hata:** A1) Miktar ≤ 0 → reddedilir (BR-01). A2) Birim `Adet`/`Paket` iken kesirli miktar → reddedilir (DD-08). A3) Zorunlu alan eksik → hangi alanın eksik olduğu gösterilir, kalem eşleştirmeye çıkmaz (BR-02). A4) Tarih geçmiş → reddedilir (BR-03). A5) Süt ürünü veya hazırlanmış yemekte (`ControlledStorageFoodProduct`) `Ambient` seçilmiş ama `IsShelfStable` işaretli değil → reddedilir (BR-05, DD-21). A6) Son kullanma ve son teslim zamanı alanlarının ikisi de boş (yalnızca üretim bilgisi girilmiş olsa bile) → reddedilir; en az birinin dolu olması yeterlidir (BR-02, DD-28).
- **İlgili FR:** FR-05, FR-06, FR-25, FR-27

### UC-04 Bağışlarını izle
- **Aktör:** Donor
- **Ön koşul:** Donor'un en az bir bağışı vardır.
- **Ana akış:** 1) Donor bağış listesini açar. 2) Sistem her bağışın, kalem bazlı koşullardan hesaplanmış genel durumunu (`Open`, `InProgress`, `PartiallyDelivered`, `Completed`, `Closed`; farklı birimler toplanmaz), kalemlerin kullanılabilir miktarını ve tahsislerini gösterir. 3) Süresi dolmuş ama işlenmemiş tahsisi ve PickedUp/AwaitingConfirmation durumundaki tahsisleri işaretler. İşlem salt okunurdur.
- **Alternatif/hata:** A1) Başka Donor'un bağışına erişim → reddedilir (BR-15). A2) Bir tahsis PickedUp/AwaitingConfirmation'da takılı kalmışsa bağış `InProgress` görünmeye devam eder; bu açık tasarım konusudur (R-04).
- **İlgili FR:** FR-07, FR-08

## Recipient

### UC-05 İhtiyaç talebi oluştur
- **Aktör:** Recipient
- **Ön koşul:** Recipient aktiftir.
- **Ana akış:** 1) Recipient kategori ve belirli ürün adı, miktar, birim, öncelik (yüksek/orta/düşük), gerekli tarih ve kabul edebildiği saklama koşulunu girer (DD-07, DD-18, DD-22). 2) Sistem talebi FR-09'un kurallarıyla doğrular (bu doğrulama `FoodProduct.Validate`'in işi değildir) ve talebi açık durumda kaydeder.
- **Alternatif/hata:** A1) Miktar ≤ 0 ya da `Adet`/`Paket` için kesirli → reddedilir (BR-01, DD-08). A2) Zorunlu alan eksik → reddedilir.
- **İlgili FR:** FR-09, FR-27

### UC-06 Taleplerini izle
- **Aktör:** Recipient
- **Ön koşul:** Recipient'ın talebi vardır.
- **Ana akış:** 1) Recipient talep listesini açar. 2) Sistem karşılanmamış miktarı, açık kapasiteyi ve açık/kapalı durumunu gösterir. İşlem salt okunurdur.
- **Alternatif/hata:** A1) Başka kurumun talebine erişim → reddedilir.
- **İlgili FR:** FR-10

### UC-07 Öneriyi kabul et
- **Aktör:** Recipient (yalnızca talebin sahibi; Admin kurum adına yapamaz — DD-15)
- **Ön koşul:** Recipient'ın talebine ait `Proposed` bir tahsis vardır.
- **Ana akış:** 1) Recipient önerileri ve gerekçelerini görür. 2) Birini kabul eder. 3) Sistem bu tahsis için süre aşımı işlemini çalıştırır ve commit eder (UC-17). 4) Tahsis hâlâ `Proposed` ise aynı transaction içinde `Accepted` olur ve gönüllüsüz bir Delivery oluşturulur (DD-13). 5) İşlem geçmişine yazılır.
- **Alternatif/hata:** A1) Teklif veya ürün süresi dolmuş → UC-17 tahsisi `Expired` yapar ve commit eder; ardından kabul reddedilir, `Expired` geçişi kalır (DD-24). A2) Öneri başka kuruma ait → reddedilir (BR-15). A3) Tahsis artık `Proposed` değil → reddedilir (FR-23). A4) Kabul transaction'ı içinde hata → hiçbir değişiklik kalmaz (BR-16).
- **İlgili FR:** FR-14, FR-15, FR-18, FR-23, FR-25

### UC-08 Öneriyi reddet
- **Aktör:** Recipient (yalnızca talebin sahibi)
- **Ön koşul:** Recipient'ın `Proposed` bir tahsisi vardır.
- **Ana akış:** 1) Recipient öneriyi reddeder. 2) Sistem tahsisi `Rejected` yapar; rezervasyon serbest kalır. 3) İşlem geçmişine yazılır.
- **Alternatif/hata:** A1) Tahsis `Proposed` değil → reddedilir. A2) Öneri başka kuruma ait → reddedilir.
- **İlgili FR:** FR-16, FR-23, FR-25

### UC-09 Teslimatı onayla
- **Aktör:** Recipient (yalnızca talebin sahibi; Admin kurum adına yapamaz — DD-15)
- **Ön koşul:** Tahsis `AwaitingConfirmation` durumundadır.
- **Ana akış:** 1) Recipient teslimatı onaylar. 2) Aynı transaction içinde tahsis `Delivered` olur, onay zamanı yazılır; talep tamamen karşılandıysa kapanır (DD-14). 3) İşlem geçmişine yazılır.
- **Alternatif/hata:** A1) Tahsis zaten `Delivered` → ikinci onay reddedilir (BR-12). A2) Tahsis henüz `AwaitingConfirmation` değil → reddedilir.
- **İlgili FR:** FR-10, FR-22, FR-23, FR-25

## Volunteer

### UC-10 Açık teslimat görevini üstlen
- **Aktör:** Volunteer
- **Ön koşul:** `Accepted` tahsise bağlı, gönüllüsü olmayan bir Delivery vardır (DD-13).
- **Ana akış:** 1) Gönüllü açık görevleri listeler. 2) Birini üstlenir. 3) Sistem bu tahsis için süre aşımı işlemini çalıştırır ve commit eder (UC-17). 4) Delivery'ye gönüllü ve atama zamanı yazılır; tahsis `Assigned` olur.
- **Alternatif/hata:** A1) Görevi başka bir gönüllü önce üstlenmiş → reddedilir (Delivery başına en fazla bir gönüllü). A2) Ürün süresi dolmuş → UC-17 tahsisi `Expired` yapar ve commit eder; üstlenme reddedilir. A3) Tahsis artık uygun durumda değil → reddedilir.
- **İlgili FR:** FR-18, FR-19, FR-23

### UC-11 Teslim alındı bildir
- **Aktör:** Volunteer
- **Ön koşul:** Tahsis `Assigned` durumundadır ve bu gönüllüye atanmıştır.
- **Ana akış:** 1) Gönüllü teslim aldığını bildirir. 2) Sistem bu tahsis için süre aşımı işlemini çalıştırır ve commit eder (UC-17). 3) Alım zamanı yazılır; tahsis `PickedUp` olur.
- **Alternatif/hata:** A1) Ürünün süresi dolmuş → UC-17 tahsisi `Expired` yapar ve commit eder; teslim alma reddedilir (BR-03). A2) Görev başka gönüllünündür → reddedilir.
- **İlgili FR:** FR-18, FR-20, FR-23

### UC-12 Ulaştırıldı bildir
- **Aktör:** Volunteer
- **Ön koşul:** Tahsis `PickedUp` durumundadır ve bu gönüllüye atanmıştır.
- **Ana akış:** 1) Gönüllü kuruma ulaştırdığını bildirir. 2) Sistem bırakma zamanını yazar; tahsis `AwaitingConfirmation` olur.
- **Alternatif/hata:** A1) Sıra dışı geçiş → reddedilir. A2) PickedUp sonrası hasar/kayıp → sorun işlem geçmişine kaydedilir; tahsisin durumu otomatik değişmez ve stok iadesi yapılmaz (DD-04). Sorun kaydını girecek rol ve çözümsüz tahsisin sonucu açık tasarım konusudur (R-04, Faz 3 öncesi). Olağan dışı kapatma ve sorun kaydı UC-18 ve UC-19 ile tasarlanmıştır (DD-39; henüz uygulanmamıştır).
- **İlgili FR:** FR-21, FR-23, FR-25

## Admin

### UC-13 Kullanıcı/kurum etkinlik yönetimi
- **Aktör:** Admin
- **Ön koşul:** Admin aktiftir.
- **Ana akış:** 1) Admin kullanıcı listesini açar. 2) Bir kullanıcıyı veya kurumu `IsActive` ile aktif (onaylı) ya da pasif yapar (DD-11). 3) Sistem değişikliği kaydeder ve işlem geçmişine yazar.
- **Alternatif/hata:** A1) Admin olmayan kullanıcı bu işlemi dener → reddedilir.
- **İlgili FR:** FR-04, FR-25

### UC-14 Kayıtları görüntüle/denetle
- **Aktör:** Admin
- **Ön koşul:** Admin aktiftir.
- **Ana akış:** 1) Admin tüm bağışları, talepleri, tahsisleri ve teslimatları görüntüler; süresi dolmuş ama işlenmemiş tahsisler işaretlidir; `AwaitingConfirmation` durumunda bekleyen teslimatlar ve teslim edilemeyen (`DeliveryFailed`) miktar ayrı gösterilir (DD-39; durum Entities'te kodlandı, bu gösterim Business'ta henüz uygulanmadı). 2) İşlem geçmişini inceler. İşlem salt okunurdur.
- **Alternatif/hata:** A1) Admin kurum adına kabul, ret veya teslim onayı yapmaya çalışır → reddedilir (DD-15). A2) Admin iş kurallarını atlayamaz (DD-09).
- **İlgili FR:** FR-07, FR-10, FR-25, FR-26

### UC-15 Eşleştirmeyi başlat
- **Aktör:** Admin (DD-01)
- **Ön koşul:** Açık talepler ve kullanılabilir kalemler vardır.
- **Ana akış:** 1) Admin eşleştirmeyi başlatır. 2) Sistem genel süre aşımı işlemini çalıştırır ve commit eder (UC-17). 3) Eşleştirme tek bir transaction olarak, hiçbir veri okunmadan önce yazma kilidi alınarak başlar; açık talepleri ve kullanılabilir kalemleri bu transaction içinde okur (DD-26). 4) Uygunluk filtresini uygular (kategori ve normalize ürün adı, birim, tarih, birebir saklama koşulu, açık kapasite, aktiflik). 5) Adayları öncelik → X/Y mesafe → talep zamanı → ID sırasıyla dizer. 6) Her aday için önerilen miktar, kilit altında okunan değerlerle min(kullanılabilir, açık kapasite) olarak hesaplanır. 7) Miktar > 0 ise `Proposed` tahsis ve AuditEvent aynı transaction'da yazılır; transaction tek commit ile tamamlanır. 8) Gerekçeler gösterilir.
- **Alternatif/hata:** A1) Hiç uygun aday yok → öneri oluşmaz, bilgi mesajı gösterilir. A2) Kategori, ürün, birim, tarih veya saklama uyumsuz → aday elenir. A3) Eş zamanlı başka bir eşleştirme kilidi tutuyor → ikinci çalıştırma kilit alınana kadar bekler; kilit bekleme süresi aşılırsa hiçbir kayıt yazılmadan hata verilir ve yeniden denenebilir. Kilit alındığında güncel kullanılabilir miktar ve açık kapasite okunduğundan aynı miktar iki kez ayrılmaz.
- **İlgili FR:** FR-11, FR-12, FR-13, FR-14, FR-18

### UC-16 Tahsisi iptal et
- **Aktör:** Admin (DD-02)
- **Ön koşul:** Tahsis `Proposed`, `Accepted` veya `Assigned` durumundadır.
- **Ana akış:** 1) Admin tahsisi seçer ve gerekçe yazar. 2) Tahsis `Cancelled` olur; rezervasyon serbest kalır. 3) Gerekçe işlem geçmişine yazılır.
- **Alternatif/hata:** A1) Gerekçe boş → reddedilir. A2) Tahsis `PickedUp` veya sonrasında → iptal reddedilir; sorun DD-04'e göre kaydedilir (R-04). PickedUp ve sonrasındaki olağan dışı sonuç iptal değildir; UC-18 ile tasarlanmıştır (DD-39).
- **İlgili FR:** FR-17, FR-23, FR-25

### UC-18 Teslimatı olağan dışı kapat (`DeliveryFailed`; tasarım hedefi, DD-39)
- **Aktör:** Admin (`CloseFailedDelivery` izni; Volunteer, Recipient ve Donor yapamaz)
- **Ön koşul:** Tahsis `PickedUp` veya `AwaitingConfirmation` durumundadır ve idari değerlendirmeye göre teslimat kuruma ulaşmamıştır. `PickedUp` sonrası gıda hâlâ ulaştırılabiliyorsa normal akış önceliklidir.
- **Ana akış:** 1) Admin tahsisi seçer ve gerekçe yazar (önceki durum, fiziksel sonuç, bilginin kaynağı; `AwaitingConfirmation` durumunda kurumun teslim almadığına ilişkin açık bilgi ve inceleme sonucu). 2) Aynı transaction içinde tahsis `DeliveryFailed` (terminal) olur; aktif rezervasyon düşer, kalem miktarı tüketilmiş sayılır (stok iadesi yoktur), talebin açık kapasitesi yeniden açılır. 3) `Delivery` zaman alanları değişmez; `ConfirmedAt` boş kalır. 4) Admin aktörü, hedef tahsis kimliği ve gerekçe ile ayrı bir `AuditEvent` yazılır.
- **Alternatif/hata:** A1) Gerekçe boş → reddedilir. A2) Tahsis başka bir durumdadır veya zaten terminaldir → reddedilir. A3) Yalnızca onay gecikmesi, kurumun sessizliği veya teknik problem vardır → kapatma gerekçesi sayılmaz. A4) Kuruma ulaştığı bilinen ama resmî onayı alınamayan teslimat `AwaitingConfirmation`'da kalır ve raporda görünür (UC-14). A5) Admin Recipient adına teslim onayı veremez (DD-15). A6) `DeliveryFailed` yeniden açılamaz. Yazılım gerekçenin doğruluğunu doğrulamaz.
- **İlgili FR:** FR-28, FR-23, FR-25

### UC-19 Teslimat sorunu kaydet (tasarım hedefi, DD-39)
- **Aktör:** Admin
- **Ön koşul:** Tahsis `PickedUp` veya `AwaitingConfirmation` durumunda ilerleyememektedir.
- **Ana akış:** 1) Admin sorunu (hasar, kayıp, ulaştırılamama, kurumun teslim almadığı beyanı vb.) açıklayarak kaydeder. 2) Ayrı bir `AuditEvent` yazılır; tahsisin durumu, miktar hesapları ve `Delivery` alanları değişmez (DD-04). 3) Sorun sonradan çözülürse teslimat normal tamamlanır.
- **Alternatif/hata:** A1) Açıklama boş → reddedilir. İlk sürümde sorun kaydını yalnızca Admin girer; gönüllü veya kurum bildirim izni yoktur.
- **İlgili FR:** FR-28, FR-25

## Sistem işlemi (aktör değil)

### UC-17 Süre aşımı işlemi (`ExpireOverdueAllocations`)
- **Tetikleme:** UC-07, UC-10, UC-11 (yalnızca ilgili tahsis için) ve UC-15 (genel) içinde, kullanıcının işleminden önce çağrılır. Listeleme senaryoları çağırmaz. Ayrı bir aktörü, Admin komutu veya izni ve arka plan servisi yoktur (DD-03, DD-24).
- **Ön koşul:** Tahsis `Proposed`, `Accepted` veya `Assigned` durumundadır (fiziksel teslim alınmamış) ve ürün ya da rezervasyon süresi dolmuştur: en erken geçerli son tarih (`ReservedUntil` = oluşturma + 24 saat, kabulde sıfırlanmaz; veya kalemin son kullanma/teslim tarihi) için `nowUtc >= son tarih` (DD-40).
- **Ana akış:** 1) Tek SQLite transaction başlar ve tek bir "şimdi" değeri alınır. 2) Uygun tahsisler durum koşuluyla `Expired` yapılır. 3) Her geçiş için bir AuditEvent yazılır (işlemi tetikleyen kullanıcı `ActorId`, eski durum açıklamada). 4) Transaction commit edilir; kullanıcının asıl işlemi bundan sonra sürer ya da reddedilir.
- **Alternatif/hata:** A1) Yazma sırasında hata → hiçbir tahsis ve AuditEvent değişmez. A2) Aynı anda başka bir işlem tahsisi ilerletmişse o tahsis atlanır. A3) İşlem tekrar çalıştırılırsa yeni bir değişiklik olmaz. A4) PickedUp ve sonrası hiçbir zaman Expired olmaz. A5) Aynı tahsiste eş zamanlı kabul (veya görev üstlenme, teslim alma) ve süre aşımı → yalnızca ilk commit edilen geçerlidir; diğer işlem anlaşılır hata alır (DD-40). A6) İlk sürüm sınırlaması: `Assigned` durumunda fiziksel teslim alma `PickedUp` olarak kaydedilmeden süre dolarsa tahsis `Expired` olabilir; yazılım fiziksel teslim almayı doğrulamaz (DD-40, R-11).
- **İlgili FR:** FR-18, FR-23, FR-25
