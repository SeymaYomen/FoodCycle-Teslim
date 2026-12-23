# FoodCycle — Sunum (demo) senaryosu

Bu belge, uygulamanın sunumda gösterilmesi için yalıtılmış ve tekrarlanabilir bir akış tanımlar. Akış, SRS AT-01 kabul senaryosunun verileriyle aynıdır ve `FoodCycle.UI.Tests` içindeki `AcceptanceScenarioUiTests` testinde ekranlar üzerinden otomatik olarak yürütülür. Akışın insan tarafından fare ve klavyeyle yürütülmesi henüz yapılmamıştır (`docs/KULLANIM_KILAVUZU.md` §6, G-13). Ekran, menü ve düğme adları 18.12.2026'da arayüz koduyla karşılaştırılmış ve aynı bulunmuştur; adım 11–12 değerleri (onaylı teslim 30, Umut Aşevi kalan 0, Öğrenci Merkezi kalan 5) aynı testte doğrulanır. Nesne yönelimli kavramların kod karşılıkları için `README.md`'ye bakınız.

## 1. Hazırlık

- Sunum her seferinde **yeni ve boş** bir demo dosyasıyla başlatılır; gerçek kullanıcı verisi içeren `%LOCALAPPDATA%\FoodCycle\foodcycle.db` dosyası kullanılmaz. `scripts\demo-baslat.ps1` her çalıştırmada `%TEMP%\FoodCycle-sunum\<tarih-saat>\demo.db` konumunda yeni bir dosya seçer ve uygulamayı `--demo --database` seçenekleriyle açar; önceki sunum dosyaları değiştirilmez. Betik 18.12.2026'da çalıştırılmış ve "Demo hesapları" penceresinin yeni dosyayla açıldığı gözlenmiştir.
- Demo hesaplarının parolaları demo dosyası ilk açıldığında rastgele üretilir ve "Demo hesapları" penceresinde gösterilir. Betik `-ParolaDosyasi` ile çalıştırılırsa parolalar ayrıca demo dosyasıyla aynı klasördeki, yalnızca geçerli Windows kullanıcısının okuyabildiği `demo-hesaplari.txt` dosyasına yazılır (DD-53; yalnızca demo veri tabanında). `-Devam` ile önceki bir demoya dönüldüğünde betik bu dosyanın yolunu yazar; dosya yoksa bu hata değildir. Sunumdan sonra parola dosyaları `-ParolaDosyalariniSil` ile silinir. Parolalar pencerede bir hesap seçilip "Parolayı kopyala" ile veya dosyadan kopyalanarak giriş penceresine yapıştırılır; ekran görüntüsüne, slayta veya teslim belgesine yazılmaz. Sunumda bu pencere yansıtılmadan kapatılmalıdır.
- Her yeni demo ayrı bir dosyadır; bir önceki demoda girilen kayıtlar yeni demoda görünmez, silinmez ve kendi klasöründe kalır. Önceki demoyla devam etmek için `-Devam` (en son değiştirilen demo dosyası) veya `-Veritabani <dosya>` kullanılır; `-Liste` önceki demo dosyalarını listeler. Devam ederken parolalar, varsa o demo klasöründeki `demo-hesaplari.txt` dosyasındadır; yoksa dosya ilk oluşturulduğunda not edilenlerdir. Açık dosyanın tam yolu giriş penceresinde ve ana pencerenin alt satırında yazılıdır.
- DevExpress deneme lisansıyla açılışta "About DevExpress" penceresi görülebilir; kapatılınca uygulama devam eder.
- Rezervasyon süresi 24 saattir; adım 7'den adım 11'e kadar olan bölüm aynı gün içinde tamamlanmalıdır.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\demo-baslat.ps1
```

Önceki demoyla devam:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\demo-baslat.ps1 -Devam
```

Betik kullanılmadan aynı sonuç, her sunumda yeni bir dosya yolu verilerek elde edilir:

```powershell
dotnet run --project FoodCycle.AppHost -- --demo --database C:\FoodCycleSunum\demo.db
```

| Hesap | Rol | Kurum | Konum (X, Y) |
|---|---|---|---|
| `firin@foodcycle.example` | Bağışçı | Güneş Fırını | (0, 0) |
| `asevi@foodcycle.example` | Alıcı kurum | Umut Aşevi | (3, 4) — fırına X/Y uzaklığı 5 |
| `ogrenci@foodcycle.example` | Alıcı kurum | Öğrenci Merkezi | (6, 8) — fırına X/Y uzaklığı 10 |
| `gonullu@foodcycle.example` | Gönüllü | — | — |
| `admin@foodcycle.example` | Admin | — | — |

X/Y uzaklığı kurgusal bir düzlemdeki koordinat farkıdır; kilometre veya süre değildir.

## 2. Akış

| Adım | Hesap | Ekran ve işlem | Gösterilecek sonuç |
|---|---|---|---|
| 1 | — | Uygulamayı yukarıdaki komutla açmak | "Demo hesapları" penceresi (yansıtılmadan kapatılır); giriş penceresi |
| 2 | — | Demo hesaplarının hazır olduğunu belirtmek | Beş hesap; parolalar kaynak kodda ve diskte açık metin olarak bulunmaz |
| 3 | Admin | Giriş | Üst bantta kullanıcı adı ve rol; sol menüde yalnızca yönetim ekranları; ilk ekran "Genel bakış" (bağış, açık talep, yanıt bekleyen teklif, teslimat ve aktif kullanıcı kartları; sayılar Business raporundan okunur); alt satırda "demo" veri tabanı türü |
| 4 | Admin | "Kullanıcılar" | Beş hesap, rolleri ve aktiflik durumları; hesapları yalnızca Admin oluşturur |
| 5 | Güneş Fırını | "Bağışlarım" → "Yeni bağış": Unlu mamul, "Ekmek", 30 Adet, saklama "Oda sıcaklığı", son kullanma tarihi 2 gün sonra, teslim son tarihi 1 gün sonra → "Kalemi listeye ekle" → "Bağışı kaydet" | Bağış "Açık"; kullanılabilir 30 |
| 6 | Umut Aşevi, sonra Öğrenci Merkezi | "Taleplerim" → "Yeni talep": Unlu mamul, "Ekmek", Adet, öncelik "Orta", son tarih 1 gün sonra, saklama "Oda sıcaklığı"; Umut Aşevi 20, Öğrenci Merkezi 15 | İki açık talep; açık kapasite 20 ve 15 |
| 7 | Admin | "Eşleştirme" → "Eşleştirmeyi çalıştır" | "2 öneri oluşturuldu."; Umut Aşevi 20 (X/Y 5), Öğrenci Merkezi 10 (X/Y 10); gerekçe sütununda öncelik, X/Y mesafe ve talep zamanı. Öncelik eşit olduğu için sırayı X/Y uzaklığı belirler |
| 8 | Umut Aşevi, sonra Öğrenci Merkezi | "Teklifler ve teslimatlar" → "Teklifi kabul et" | Tahsisler "Kabul edildi"; sağdaki süreç çizelgesinde "Öneri oluşturuldu" ve "Teklif kabul edildi" tamamlanmış, "Gönüllü atandı" bekleniyor |
| 9 | Gönüllü | "Açık görevler" → iki görev için "Görevi üstlen"; "Görevlerim" → "Teslim aldım" | Açık görevlerde adres yok; üstlenince alış ve bırakma adresleri görünür; durum "Teslim alındı"; bağışçının "Tahsisler" sütununda "teslimatta, onay bekleniyor" |
| 10 | Gönüllü | "Görevlerim" → "Teslim ettim" | Durum "Onay bekliyor" |
| 11 | Umut Aşevi, sonra Öğrenci Merkezi | "Teklifler ve teslimatlar" → "Teslimi onayla" | Durum "Teslim edildi"; Umut Aşevi talebi kapanır (kalan 0); Öğrenci Merkezi talebi açık kalır (kalan 5) |
| 12 | Admin | "Genel bakış" → "Tahsisler ve teslimatlar" | "Genel bakış"ta "Onaylı teslimat" kartı 2, "Tahsis durumları" kartında "Teslim edildi 2 tahsis"; "Dikkat gerektirenler" listesinde Öğrenci Merkezi'nin açık kapasitesi (5) için eşleştirme satırı. Tahsis ekranında "Tamamlanan" süzgeci ve bir tahsisin altı adımı tamamlanmış süreç çizelgesi |
| 12a | Admin | "Raporlar" → "Raporu getir" | "Özet grafikler" sekmesinde onaylı teslimat 2 kayıt; onaylı teslim 30; Ekmek kullanılabilir 0; Umut Aşevi karşılanmamış 0, Öğrenci Merkezi karşılanmamış 5; teslim başarısız 0 |
| 12b | Admin | "PDF Olarak Kaydet" → konum seçmek → dosyayı açmak | Ekrandaki değerleri içeren PDF; başlık bandı, tablolar ve sayfa numarası; adres ve e-posta yok |
| 13 | Admin | "İşlem geçmişi" | Oluşturma, öneri, kabul, üstlenme, teslim alma, bırakma ve onay olayları; her olayda işlemi yapan kullanıcı ve zaman |
| 14 | — | Uygulamayı kapatıp aynı komutla yeniden açmak | Demo parolaları yeniden gösterilmez; giriş penceresi |
| 15 | Admin | Giriş → "Raporlar" ve "Bağışlar" | Adım 12'deki değerler aynıdır; veri kalıcıdır |

## 3. Sunumda belirtilecek sınırlamalar

- **R-11 (açık risk):** Gönüllü gıdayı fiziksel olarak aldığı hâlde "Teslim aldım" seçmezse, rezervasyon süresi (24 saat) dolduğunda tahsis "Süresi doldu" olabilir ve aynı miktar yeniden önerilebilir. Yazılım fiziksel teslim almayı doğrulamaz. Gönüllü ekranındaki uyarı bu sınırlamayı belirtir. Gerçek saha kullanımı öncesinde ayrı bir işletim kararı gerekir; uygulama yerel akademik demo içindir ve üretim kullanımına hazır değildir.
- Saklama koşulu ve raf ömrü bağışçı beyanıdır; yazılım gıda güvenliğini doğrulamaz.
- Başlangıç parolaları kullanıcıya uygulama dışında iletilir; parola değiştirme işlevi yoktur (DD-49).
- Uygulama DevExpress deneme lisansıyla derlenmektedir; derleme çıktısı deneme bildirimine göre yeniden dağıtılamaz (`docs/TESLIM.md` §4).
- Bir işlem sürerken pencere kapatılırsa işlem ya tamamen kaydedilmiş ya da hiç kaydedilmemiş olur; uygulama hata penceresi göstermez (otomatik test: `CloseDuringOperationUiTests`).

## 4. İsteğe bağlı ek gösterimler

Süre izin verirse `docs/KULLANIM_KILAVUZU.md` §6 C bölümünden G-19 (teklif reddi ve yeniden önerilmeme), G-21 ve G-22 (sorun kaydı ve başarısız teslimatın kapatılması; teslim edilemeyen miktarın stoğa dönmemesi) gösterilebilir.
