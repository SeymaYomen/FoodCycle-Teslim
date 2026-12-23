# FoodCycle — Arayüz Kullanım Kılavuzu

Bu belge FoodCycle masaüstü uygulamasının (Faz 5, DESIGN_DECISIONS DD-48) ekranlarını, rol bazlı iş akışlarını ve elle yapılacak arayüz denetimini tanımlar. Derleme ve çalıştırma komutları depo kökündeki `README.md` dosyasındadır.

## 1. Başlatma

| Komut | Veri tabanı | İlk açılış |
|---|---|---|
| `FoodCycle.AppHost.exe` | Üretim: `%LOCALAPPDATA%\FoodCycle\foodcycle.db` | Kullanıcı yoksa ilk kurulum penceresi |
| `FoodCycle.AppHost.exe --demo` | Demo: `%LOCALAPPDATA%\FoodCycle\foodcycle-demo.db` | Demo hesapları penceresi (parolalar gösterilir; `--demo-parola-dosyasi` ile ayrıca demo dosyasının yanındaki `demo-hesaplari.txt` dosyasına yazılır) |
| `FoodCycle.AppHost.exe --database <tam yol>` | Belirtilen dosya (üretim türü) | Kullanıcı yoksa ilk kurulum penceresi |
| `FoodCycle.AppHost.exe --demo --database <tam yol>` | Belirtilen dosya (demo türü) | Demo hesapları penceresi |
| `scripts\demo-baslat.ps1` (depo kökünden) | Her çalıştırmada yeni dosya: `%TEMP%\FoodCycle-sunum\<tarih-saat>\demo.db` (demo türü) | Demo hesapları penceresi; sunum için önerilir |
| `scripts\demo-baslat.ps1 -Devam` | En son değiştirilen demo dosyası (önceki kayıtlar görünür) | Giriş penceresi; parolalar dosya ilk oluşturulduğunda not edilenlerdir |
| `scripts\demo-baslat.ps1 -Veritabani <dosya>` / `-Liste` | Verilen demo dosyası / önceki demo dosyalarının listesi | Giriş penceresi / uygulama açılmaz |
| `scripts\demo-baslat.ps1 -ParolaDosyasi` / `-ParolaDosyalariniSil` | Yeni demo; parolalar ayrıca yalnızca geçerli kullanıcının okuyabildiği `demo-hesaplari.txt` dosyasına yazılır / önceki demoların parola dosyaları silinir (veri tabanları kalır) | Demo hesapları penceresi / uygulama açılmaz |

Geçersiz bağımsız değişkende uygulama kullanım bilgisini içeren bir hata penceresi gösterip kapanır. Giriş penceresi kullanılan veri tabanının türünü (üretim veya demo) ve dosyanın tam yolunu gösterir. Ana pencerenin alt satırında tür, dosya adı ve klasör adı yazar; tam yol sağdaki "Tam yolu göster" bağlantısıyla açılır; kayıtlar yalnızca o dosyada bulunur. Yeni demo yeni bir dosya olduğundan önceki demonun kayıtları orada görünmez.

## 2. İlk kurulum ve giriş

**İlk kurulum** (yalnızca üretim veri tabanında, hiç kullanıcı yokken): "Ad soyad", "E-posta", "Parola" ve "Parola (tekrar)" alanları doldurulur ve "Yönetici hesabını oluştur" seçilir. Parolalar eşleşmezse kayıt yapılmaz. Oluşturulan hesap ilk Admin hesabıdır; ardından giriş penceresi açılır. Kullanıcısı olan bir veri tabanında bu pencere bir daha açılmaz. Parola en az 15 karakter (Unicode kod noktası) ve en çok 128 karakter olmalıdır; karmaşıklık kuralı yoktur, boşluklar parolanın parçasıdır. Kullanıcısı olup aktif yöneticisi olmayan veri tabanında uygulama açıklama gösterip kapanır; yönetici kendiliğinden oluşturulmaz. Bu durumda yedekten geri yükleme yapılır (`docs/DATABASE.md` §8).

**Diğer hesaplar:** ilk kurulumdan sonra bütün hesapları Admin oluşturur (§4.1, "Yeni kullanıcı"); halka açık kayıt yoktur.

**Demo hesapları** (demo veri tabanının ilk açılışında): beş hesabın e-postası ve parolası gösterilir. Parolalar kaynak kodda ve veri tabanında açık metin olarak bulunmaz (veri tabanında yalnızca özetleri vardır); isteğe bağlı olarak (DD-53; `--demo-parola-dosyasi`, betikte `-ParolaDosyasi`) yalnızca demo veri tabanında, demo dosyasıyla aynı klasördeki `demo-hesaplari.txt` dosyasına da yazılır ve pencerede bu dosyanın yolu gösterilir. Dosyayı yalnızca geçerli Windows kullanıcısı okuyabilir; dosya paylaşılmaz ve demodan sonra `scripts\demo-baslat.ps1 -ParolaDosyalariniSil` ile silinir. Üretim veri tabanı için parola dosyası yazılmaz. Seçenek verilmezse parolalar yalnızca bu pencerede gösterilir. Bir satır seçilip "Parolayı kopyala" düğmesi (veya Ctrl+C) kullanıldığında panoya yalnızca o hesabın parolası kopyalanır; parola giriş penceresine Ctrl+V ile yapıştırılır. Pencerenin alt satırı hangi hesabın parolasının kopyalandığını bildirir, parolayı yazmaz. Parola dosyası da kaybedilirse demo veri tabanı dosyası silinip uygulama `--demo` ile yeniden açılır.

| Hesap | Rol | Kurum |
|---|---|---|
| `firin@foodcycle.example` | Bağışçı | Güneş Fırını |
| `asevi@foodcycle.example` | Alıcı kurum | Umut Aşevi |
| `ogrenci@foodcycle.example` | Alıcı kurum | Öğrenci Merkezi |
| `gonullu@foodcycle.example` | Gönüllü | — |
| `admin@foodcycle.example` | Admin | — |

**Giriş:** e-posta ve parola girilip "Giriş yap" seçilir. E-posta büyük/küçük harf duyarsızdır. "Parolayı göster" seçeneği yazılan parolayı ekranda görünür yapar (her açılışta kapalı başlar; parola hiçbir yere kaydedilmez). Hatalı bilgide parola alanı temizlenir ve tek bir genel hata mesajı gösterilir; pasif hesap yalnızca doğru paroladan sonra bildirilir. "Çıkış yap" oturumu kapatır ve giriş penceresine döner.

## 3. Ana pencere

Pencerenin üstündeki yeşil marka bandı uygulama adını, oturum açan kullanıcının adını, rolünü ve veri tabanı türünü gösterir; "Çıkış yap" düğmesi bu banttadır. Solda simgeli menü, ortada sayfa başlığı ve ekran içeriği, altta oturum bilgisi yer alır.

**Genel bakış:** her rolün ilk ekranıdır. Rol kapsamlı özet kartları (ör. Admin için bağış, açık ihtiyaç talebi, yanıt bekleyen teklif, onay bekleyen teslimat, onaylı teslimat, teslim başarısız, süresi dolmuş ancak işlenmemiş tahsis ve aktif kullanıcı sayıları), tahsis durumlarının dağılımı ve rolün sıradaki adımları gösterilir. Sayılar Business raporundan (`ReportingService`) okunur; ekran veri tabanına yazmaz ve miktar hesaplamaz. Farklı birimlerdeki miktarlar toplanmaz. Bir karta tıklamak ilgili ekranı açar.

**Tablolar:** "Durum" sütunu renkli rozetle gösterilir; liste boşken tablonun ortasında ne yapılacağını belirten bir ileti görünür; araç çubuğunun sağında kayıt sayısı ve "Yenile" bulunur. Birincil işlem (ör. "Yeni bağış", "Eşleştirmeyi çalıştır") yeşil düğmedir; satır işlemleri simgeli düğmelerdir ve yalnızca seçili satırın durumuna uygun olduğunda etkindir. Açıklamalar yeşil, uyarılar sarı kutularda gösterilir. Tabloda temel sütunlar bulunur; diğer bilgiler sağdaki ayrıntı panelindedir ve sütun başlığının sağ tık menüsündeki sütun seçiciyle tabloya eklenebilir. Kısa pencerede bağış listesinin arama kutusu gizlenir; Ctrl+F ile açılır.

**Süzgeçler ve ayrıntı paneli:** Tahsis, bağış, talep ve kullanıcı listelerinin üstündeki "Göster:" düğmeleri listeyi duruma göre daraltır (ör. "Yanıt bekleyen", "Devam eden", "Tamamlanan", "Sorunlu", "Kapanan"); seçili süzgeç yeşil ve kalın yazıyla gösterilir, "Tümü" bütün kayıtları gösterir. Süzgeç veriyi değiştirmez. Tahsis, açık görev, bağış, talep ve eşleştirme ekranlarında seçili kaydın ayrıntısı sağdaki panelde görünür: durum, "Sıradaki işlem", kayıt bilgileri ve açıklama. Tahsis ayrıntısında teslimat süreç çizelgesi bulunur: tamamlanan adımlar yeşil onay işaretiyle ve kayıt zamanıyla, sıradaki adım "Bekleniyor" notuyla gösterilir; ret, iptal, süre dolması ve başarısız teslimat ayrı bir bitiş adımıyla gösterilir ve sonraki adımlar "Kaydedilmedi" olarak işaretlenir (yazılım fiziksel olayları doğrulamaz). Kaydı olmayan adım tamamlanmış gösterilmez. Açık görev ayrıntısında adres yoktur. Yöneticinin genel bakışındaki "Dikkat gerektirenler" listesinde bir satıra tıklamak ilgili ekranı ilgili süzgeçle açar. Zorunlu form alanları kırmızı yıldızla işaretlidir; bağış kaydedilmeden önce kalemlerin özeti onaya sunulur.

Sol menü yalnızca kullanıcının rolüne açık ekranları gösterir. Menüde bir ekranın bulunmaması yalnızca yönlendirmedir; her işlem Business katmanında rol, aktiflik ve kayıt sahipliğiyle yeniden denetlenir. Listeler salt okunurdur; arama kutusu, sütuna göre sıralama ve gruplama desteklenir. "Yenile" listeyi veri tabanından yeniden okur. İşlem sürerken ekran kısa süre kapalı görünür; bu sırada ikinci tıklama yeni işlem başlatmaz.

Hatalar Türkçe başlık ve Business mesajıyla gösterilir (ör. "Yetkisiz işlem", "İşlem bu durumda yapılamaz", "Veri tabanı meşgul"). Beklenmeyen bir hata oluşursa teknik ayrıntı gösterilmez; ayrıntı `%LOCALAPPDATA%\FoodCycle\logs` altındaki teşhis dosyasına yazılır.

## 4. Rol ekranları

### 4.1 Admin ("Yönetim")

| Ekran | İşlemler |
|---|---|
| Kullanıcılar | "Yeni kullanıcı": rol, ad soyad, e-posta, başlangıç parolası ve tekrarı; bağışçı ve alıcı kurum için ayrıca kurum adı, adres ve X/Y konumu (gönüllü ve yönetici için bu alanlar kapalıdır). Aynı e-postayla (büyük/küçük harf farkı dahil) ikinci hesap açılamaz. Başlangıç parolası kullanıcıya uygulama dışında iletilir; parola değiştirme işlevi yoktur. "Etkinleştir", "Pasifleştir" (onay sorulur). Admin kendi hesabını pasifleştiremez ("İşlem bu durumda yapılamaz"). Pasifleştirme mevcut tahsisleri iptal etmez. |
| Eşleştirme | "Eşleştirmeyi çalıştır". Sonuçta oluşturulan öneriler; öncelik, X/Y uzaklık, talep zamanı, önerilen miktar, rezervasyon sonu ve sıralama gerekçesi gösterilir. Gerekçe sütunu sıralamada kullanılan değerleri tek cümlede verir (ör. "Öncelik: Yüksek; X/Y mesafe: 5 (kilometre değil); talep zamanı: …"). Çalıştırmadan önce süresi dolan tahsis sayısı bildirilir. Uzaklık koordinat farkıdır, kilometre değildir. |
| Tahsisler ve teslimatlar | Bütün tahsisler. "Tahsisi iptal et" (gerekçe zorunlu), "Sorun kaydet" (durumu değiştirmez), "Başarısız teslimi kapat" (gerekçe zorunlu; "Onay bekliyor" durumunda alıcının teslim almadığı onayı ve bilginin kaynağı da zorunlu; geri alınamaz), "İşlem geçmişi". |
| Bağışlar, İhtiyaç talepleri | Bütün kayıtlar ve hesaplanan miktarlar (salt okunur). |
| İşlem geçmişi | Bütün denetim kayıtları (salt okunur). |
| Raporlar | Genel rapor (§4.5). |

### 4.2 Bağışçı ("Bağışçı")

| Ekran | İşlemler |
|---|---|
| Bağışlarım | "Yeni bağış": kalem alanları (kategori, ürün adı, miktar, birim, saklama koşulu beyanı, raf ömürlü beyanı, son kullanma tarihi, teslim son tarihi, ambalaj bilgisi) doldurulup "Kalemi listeye ekle" seçilir; birden çok kalem eklenebilir; "Bağışı kaydet" bütün kalemleri tek işlemde kaydeder. Liste bağış durumunu, alttaki tablo seçili bağışın kalemlerini ("Kullanılabilir", "Rezerve", "Teslim edilen (onaylı)" miktarları ve "Tahsisler" sütunu; başarısız teslim varsa "Teslim başarısız") gösterir. Son tarih ve saklama bilgileri ayrıntı panelindedir. Kayıtlı bağış düzenlenemez ve silinemez. |
| Tahsislerim | Kendi kalemlerine ait tahsisler (salt okunur). Alış adresi olarak yalnızca kendi adresi görünür; alıcı kurumun adresi gösterilmez. |
| Raporlar | Kendi bağışlarının raporu (§4.5). |

Saklama koşulu ve raf ömrü bilgisi bağışçı beyanıdır; yazılım gıda güvenliğini doğrulamaz.

**"Tahsisler" sütunu** (bağış kalemlerinde ve ihtiyaç taleplerinde, FR-07): her tahsis "#no durum miktar" biçiminde yazılır (ör. "#3 Önerildi 10"). Parantez içindeki işaretler: "süresi doldu, işlenmedi" (rezervasyon süresi geçmiş, durum henüz "Süresi doldu" olarak kaydedilmemiş; bir sonraki eşleştirme, kabul, üstlenme veya teslim alma işleminde kaydedilir ve miktar yeniden kullanılabilir olur), "teslimatta, onay bekleniyor" (gıda gönüllüde veya kurumda) ve "sorun kaydı var" (Admin sorun kaydetmiştir; sorun açıklaması bu sütunda gösterilmez). Liste açmak hiçbir kaydı değiştirmez.

### 4.3 Alıcı kurum ("Alıcı kurum")

| Ekran | İşlemler |
|---|---|
| Teklifler ve teslimatlar | "Teklifi kabul et", "Teklifi reddet" (onay sorulur; reddedilen kalem–talep çifti yeniden önerilmez), "Teslimi onayla" (yalnızca gönüllü teslim ettikten sonra). |
| Taleplerim | "Yeni talep": kategori, ürün adı, miktar, birim, öncelik, son tarih ve kabul edilen saklama koşulu. Liste "Rezerve", "Teslim edilen (onaylı)", "Karşılanmamış" ve "Açık kapasite" miktarlarını ve "Tahsisler" sütununu, başarısız teslim varsa "Teslim başarısız" miktarını gösterir. Talep, tamamı teslim onaylandığında kendiliğinden kapanır; elle kapatma yoktur (DD-14). |
| Raporlar | Kendi taleplerinin raporu (§4.5). |

"Teslim başarısız" (DeliveryFailed) miktarı karşılanmış sayılmaz.

### 4.4 Gönüllü ("Gönüllü")

| Ekran | İşlemler |
|---|---|
| Açık görevler | Kabul edilmiş ve gönüllüsü olmayan tahsisler; kurum adları görünür, adresler görev üstlenilmeden gösterilmez. "Görevi üstlen". |
| Görevlerim | Üstlenilen görevlerin alış ve bırakma adresleri. "Teslim aldım" (fiziksel teslim alma anında seçilir), "Teslim ettim". Bir gönüllü başka gönüllünün görevini ilerletemez. |
| Raporlar | Kendi görevlerinin raporu (§4.5). |

Ekrandaki uyarı R-11 sınırlamasını belirtir: gıda fiziksel olarak alındığı hâlde "Teslim aldım" seçilmezse rezervasyon süresi dolduğunda tahsis "Süresi doldu" olabilir ve miktar yeniden önerilebilir. Yazılım fiziksel teslim almayı doğrulamaz.

### 4.5 Raporlar (bütün roller)

"Başlangıç" ve "Bitiş" boş bırakılırsa bütün kayıtlar raporlanır; doldurulursa bağış, talep ve tahsisler oluşturulma zamanına göre süzülür (başlangıç dahil, bitiş hariç). "Raporu getir" seçilir. Özet satırı onaylı teslimat, onay bekleyen, teslim başarısız ve süresi dolmuş ama işlenmemiş tahsis sayılarını gösterir. Sekmeler: Ürünler (bağışlanan, aktif rezervasyon, onaylı teslim, teslim başarısız, kullanılabilir), İhtiyaçlar (istenen, onaylı teslim, teslim başarısız, aktif rezervasyon, karşılanmamış, açık kapasite), Onaylı teslimatlar, Tahsis durumları ve yalnızca Admin için Kullanıcılar. Her rol yalnızca kendi kapsamını görür: Admin genel, bağışçı kendi bağışları, alıcı kurum kendi talepleri, gönüllü kendi görevleri. Miktarlar raporun alındığı andaki durumdur; farklı birimler toplanmaz; onay bekleyen ve teslim edilemeyen miktar teslim edilmiş sayılmaz. Raporlarda adres ve e-posta yoktur. Rapor veri tabanını değiştirmez.

**PDF olarak kaydetme:** "PDF Olarak Kaydet" seçilir, dosya adı ve klasör belirlenir. Rapor seçili tarih aralığıyla yeniden alınır ve kapsamdaki bütün tablolar tek belgeye yazılır. Pencerede vazgeçilirse dosya oluşmaz. Dosya başka bir programda açıksa veya klasöre yazılamıyorsa uyarı gösterilir ve eski dosya korunur. Yazdırma için kaydedilen PDF kullanılır; uygulamada ayrı bir yazdırma komutu ve Excel çıktısı yoktur.

## 5. Örnek akış (AT-01)

1. Güneş Fırını: 30 adet ekmek bağışı.
2. Umut Aşevi: 20 adet ekmek talebi; Öğrenci Merkezi: 15 adet ekmek talebi (aynı öncelik).
3. Admin: "Eşleştirmeyi çalıştır" → 20 ve 10 adetlik iki öneri.
4. İki alıcı kurum teklifi kabul eder.
5. Gönüllü her iki görevi üstlenir, "Teslim aldım" ve "Teslim ettim" seçer.
6. İki alıcı kurum "Teslimi onayla" seçer.
7. Sonuç: onaylı teslim 30; Umut Aşevi kalan 0 (kapandı); Öğrenci Merkezi kalan 5 (açık); kullanılabilir ekmek 0. Uygulama kapatılıp açıldığında aynı değerler görünür.

Bu akış `FoodCycle.UI.Tests` içindeki `AcceptanceScenarioUiTests` testinde ekranlar üzerinden otomatik olarak yürütülür. Test, insan etkileşiminin yerini tutmaz.

## 6. Elle arayüz denetim listesi

Aşağıdaki liste insan tarafından fare ve klavyeyle **sırasıyla** yürütülür; hiçbir madde henüz bu biçimde denetlenmemiştir. A bölümü boş bir üretim dosyasıyla, B ve C bölümleri yeni bir demo dosyasıyla yapılır; gerçek `%LOCALAPPDATA%\FoodCycle` dosyaları kullanılmaz. Komutlar depo kökünde PowerShell ile çalıştırılır; `C:\FoodCycleDeneme` yerine yazılabilir herhangi bir klasör seçilebilir. Demo parolaları yalnızca yerel olarak not edilir; ekran görüntüsüne veya belgeye yazılmaz. Her maddenin sonucu (uyuyor / uymuyor ve gözlem) ayrı bir notta kaydedilir. Bu liste, 17.12.2026 sürümündeki E-01…E-22 maddelerinin tamamını içerir (E-01 → G-01, E-02 → G-02, E-03 → G-04, E-04 → G-11, E-05 → G-05, E-06 → G-10/G-12, E-07 → G-13, E-08 → G-19, E-09 → G-20, E-10 → G-08, E-11 → G-22, E-12 → G-24, E-13 → G-28, E-14 → G-10, E-15 → G-18, E-16 → G-06, E-17 → G-07, E-18 → G-06, E-19 → G-23, E-20 → G-16, E-21 → G-16, E-22 → G-31).

**A. Üretim dosyası: ilk kurulum, giriş ve hesap yönetimi**

```powershell
dotnet run --project FoodCycle.AppHost -- --database C:\FoodCycleDeneme\uretim.db
```

| No | Adım | Beklenen |
|---|---|---|
| G-01 | Uygulamayı yukarıdaki komutla ilk kez açmak | Deneme lisansında önce "About DevExpress" penceresi görülebilir (otomatik açılış denetiminde görüldü); kapatıldıktan sonra ilk kurulum penceresi; alanlar ve düğmeler kesilmeden görünür |
| G-02 | Farklı iki parolayla kurulum | "Parolalar eşleşmiyor."; kayıt yok |
| G-03 | 14 karakterlik parolayla kurulum | "en az 15" uyarısı; kayıt yok |
| G-04 | Geçerli kurulum; uygulamayı kapatıp aynı komutla yeniden açmak | Giriş penceresi; kurulum penceresi açılmaz |
| G-05 | Hatalı parolayla giriş | Tek genel hata mesajı; parola alanı boş |
| G-06 | Admin olarak "Yeni kullanıcı" ile bağışçı, alıcı kurum ve gönüllü hesabı oluşturmak; gönüllü seçiliyken kurum alanlarına bakmak | Hesaplar "Kullanıcılar" listesinde; gönüllüde kurum adı, adres ve konum alanları kapalı |
| G-07 | Mevcut bir e-postayı büyük harflerle yazarak veya 14 karakterlik parolayla hesap oluşturmak | Hata mesajı; hesap oluşmaz |
| G-08 | Admin olarak kendi hesabını pasifleştirmek | "İşlem bu durumda yapılamaz" |
| G-09 | Gönüllüyü pasifleştirip gönüllü olarak önce yanlış, sonra doğru parolayla girmek; ardından Admin ile yeniden etkinleştirmek | Yanlış parolada genel hata; doğru parolada pasif hesap mesajı; etkinleştirme sonrası giriş açılır |
| G-10 | Her yeni hesapla giriş yapıp "Çıkış yap" seçmek | Her hesap yalnızca kendi rolünün menüsüyle açılır; çıkışta giriş penceresine dönülür ve önceki ekranlar kapanır |

**B. Demo dosyası: uçtan uca akış**

```powershell
dotnet run --project FoodCycle.AppHost -- --demo --database C:\FoodCycleDeneme\demo.db
```

| No | Adım | Beklenen |
|---|---|---|
| G-11 | Demo dosyasıyla ilk açılış; bir hesap seçip "Parolayı kopyala" | Demo hesapları penceresi; beş hesap; parolalar yalnızca bu pencerede; alt satırda yalnızca e-posta yazar ve giriş penceresine yapıştırılan parola ile giriş yapılır |
| G-12 | Beş hesabın her biriyle giriş | Menüde yalnızca o rolün ekranları |
| G-13 | `docs/DEMO_SENARYOSU.md` adım 5–11'i yürütmek | Her adımda belgede yazan durum ve miktarlar |
| G-14 | Eşleştirme sonucunda sütunlara ve gerekçeye bakmak | Öncelik, X/Y mesafe, talep zamanı, önerilen miktar, rezervasyon sonu ve gerekçe görünür; gerekçe aynı satırdaki değerlerle uyumlu; "km" yazmaz |
| G-15 | Bağışçı "Bağışlarım" ve alıcı kurum "Taleplerim" ekranlarında "Tahsisler" sütunu (kabulden sonra ve gönüllü teslim aldıktan sonra) | Tahsis numarası, durum ve miktar; teslim alındıktan sonra "teslimatta, onay bekleniyor" |
| G-16 | Raporlar: her rolle "Raporu getir"; ardından bitişi başlangıçtan önce seçmek | Admin raporunda onaylı teslim 30; her rol yalnızca kendi kapsamını görür; ters tarih aralığında hata mesajı, rapor değişmez |
| G-17 | Admin "İşlem geçmişi" | Öneri, kabul, üstlenme, teslim alma, bırakma ve onay olayları; parola veya adres içermez |
| G-18 | Uygulamayı kapatıp aynı komutla yeniden açmak, tekrar giriş yapmak | Kayıtlar ve rapor değerleri korunur; demo parolaları yeniden gösterilmez |

**C. Hata yolları, yetki ve dayanıklılık (aynı demo dosyası)**

| No | Adım | Beklenen |
|---|---|---|
| G-19 | Güneş Fırını ile yeni bir bağış, Umut Aşevi ile uygun bir talep; Admin eşleştirme; Umut Aşevi teklifi önce "Vazgeç", sonra onayla reddetmek | "Vazgeç" durumu değiştirmez; onayla "Reddedildi"; yeniden eşleştirmede aynı kalem–talep çifti önerilmez |
| G-20 | Admin ile ikinci bir gönüllü hesabı açmak; yeni bir öneri kabul edildikten sonra birinci gönüllü görevi üstlenmek; ikinci gönüllü ile aynı görevde "Teslim aldım" denemek | İkinci gönüllü görevi görmez veya "Yetkisiz işlem"; durum değişmez |
| G-21 | Birinci gönüllü "Teslim aldım"; Admin "Sorun kaydet"; bağışçı ve alıcı ekranlarında "Tahsisler" sütunu | Durum değişmez; sütunda "sorun kaydı var"; sorun açıklaması görünmez |
| G-22 | Admin "Başarısız teslimi kapat" (önce gerekçesiz, sonra gerekçeyle) | Gerekçesiz kapatılmaz; sonuçta "Teslim başarısız"; bağışçı ekranında kullanılabilir miktar artmaz; talepte miktar karşılanmış sayılmaz |
| G-23 | Bağışçı, alıcı kurum ve gönüllü ekranlarında adreslere bakmak (açık görevler, görevlerim, tahsislerim, işlem geçmişi) | Bağışçı ve alıcı yalnızca kendi adresini, gönüllü yalnızca üstlendiği görevin adreslerini görür; açık görevlerde adres yok |
| G-24 | Bir işlem düğmesine (ör. "Eşleştirmeyi çalıştır", "Teklifi kabul et") hızlı art arda tıklamak | Tek kayıt veya tek işlem; hata penceresi yok |
| G-25 | Sol menüde ekranlar arasında hızla art arda geçmek; her ekranda "Yenile"ye basmak | Hata penceresi yok; listelerde yinelenen satır yok |
| G-26 | Bir işlem sürerken (ör. eşleştirme) pencereyi kapatmak; uygulamayı yeniden açmak | Hata penceresi yok; işlem ya tamamen kaydedilmiş ya da hiç kaydedilmemiş (yarım tahsis veya olay yok) |
| G-27 | Aynı demo dosyasıyla iki uygulama penceresini ayrı süreç olarak açıp ikisinde aynı anda eşleştirme çalıştırmak | Toplam öneri miktarı stoktan fazla değil; biri "Veri tabanı meşgul" görebilir; yeniden deneme tutarlı |
| G-28 | Windows ekran ölçeğini %100, %125 ve %150 yaparak (oturumu kapatıp açmak gerekebilir) ana pencereyi ve formları açmak | İçerikler taşmaz; düğme ve sütun başlıkları kesilmez |
| G-29 | Bütün ekranlarda metinleri gözden geçirmek | Mesafe "km" veya süre olarak gösterilmez; mesajlar Türkçe ve anlaşılır; teknik hata metni (istisna, SQL, dosya yolu) görünmez |
| G-30 | Gönüllü ekranındaki R-11 uyarısını okumak | Uyarı, "Teslim aldım" seçilmezse sürenin dolabileceğini belirtir |
| G-31 | Uygulama kapalıyken demo dosyasının yedeğini almak, bir kayıt ekleyip yedeği geri yüklemek (`docs/DATABASE.md` §8) | Uygulama yedekteki verilerle açılır; eklenen kayıt görünmez |
| G-32 | Her rolle girişte açılan "Genel bakış" ekranındaki kartları, ilgili listelerle (ör. "Tahsisler ve teslimatlar", "Raporlar") karşılaştırmak; bir karta tıklamak | Kart sayıları listelerle tutarlı; tıklanan kart ilgili ekranı açar; ekranda taşan veya kesilen metin yok (18.12.2026 arayüz yenilemesiyle eklenmiştir; kabul matrisi maddesi değildir) |
| G-33 | Admin: "Tahsisler ve teslimatlar" ekranında farklı durumdaki tahsisleri seçmek (teslim edilmiş, önerilmiş, reddedilmiş veya başarısız) | Sağdaki süreç çizelgesinde yalnızca gerçekleşen adımlar onaylı ve zamanlı; sıradaki adım "Bekleniyor"; ret veya başarısız teslimatta ayrı bitiş adımı ve "Kaydedilmedi" adımları; "Sıradaki işlem" metni duruma uygun (22.12.2026 eklendi; kabul matrisi maddesi değildir) |
| G-34 | Liste ekranlarında "Göster:" süzgeçlerine sırayla tıklamak; "Tümü"ye dönmek | Liste ve kayıt sayısı süzgece göre değişir; seçili süzgeç yeşil; boş süzgeçte "Bu süzgece uyan kayıt yok" iletisi; veri değişmez |
| G-35 | Admin: "Genel bakış"ta "Dikkat gerektirenler" listesindeki bir satıra tıklamak; Sekme ile satıra gelip Enter'a basmak | İlgili ekran açılır ve satırda yazan süzgeç seçilir; klavyeyle seçilen satırın çerçevesi görünür |
| G-36 | Bağışçı: "Yeni bağış"ta iki kalem ekleyip "Bağışı kaydet"; önce "Hayır", sonra "Evet" demek | Zorunlu alanlarda kırmızı yıldız; onay penceresinde kalemlerin ürün, miktar, birim ve son tarih özeti; "Hayır"da kayıt yapılmaz, "Evet"te bağış listede görünür |
| G-37 | Her rolle "Raporlar" → "PDF Olarak Kaydet": önce pencerede vazgeçmek, sonra kaydetmek; PDF açıkken aynı adla yeniden kaydetmek; dosyayı bir PDF okuyucuda incelemek | Vazgeçince dosya oluşmaz; açık dosyada anlaşılır uyarı; belgede yalnızca rolün kapsamı, seçili tarih aralığı, Türkçe karakterler ve sayfa numarası doğru; adres ve e-posta yok |

"süresi doldu, işlenmedi" işareti rezervasyon süresinin (24 saat) geçmesini gerektirdiği için bu listede yoktur; otomatik testlerle gerçek SQLite ve gerçek DevExpress ekranları üzerinde sınanmıştır (`AcceptanceGapUiTests`, `SqliteQueryIntegrationTests`). Beklenmeyen hata penceresi elle tetiklenemez; davranışı otomatik testle sınanmıştır (`PresentationTests`).

Bilinen küçük görünüm sınırı: yeni bağış penceresinde kalem tablosu boşken bazı sütun başlıkları kısaltılmış görünebilir.

### 6.1 İleti denetimi (G-29 ayrıntısı; NFR-05, BR-18)

Aşağıdaki iletiler Business katmanının kullanıcıya döndürdüğü metinlerdir; ekran, hata türüne göre bir başlık ve gerekirse yönlendirme ekler.
Her satır demo dosyasıyla tetiklenir ve şu üç soruya göre değerlendirilir: ileti doğru mu, Türkçe ve anlaşılır mı, kullanıcıya ne yapacağını
söylüyor mu? Sonuç (uyuyor / uymuyor ve gözlem) G-29 notuna yazılır.

| No | Tetikleme | Beklenen ileti |
|---|---|---|
| İ-01 | Giriş ekranında doğru e-posta, yanlış parola | "E-posta veya parola hatalı." |
| İ-02 | Giriş ekranında e-posta alanını boş bırakıp parola yazmak | "Giriş bilgileri geçersiz. Lütfen e-posta ve parolanızı kontrol edin." ve "E-posta adresi boş olamaz." |
| İ-03 | Admin bağışçıyı pasifleştirir; bağışçı giriş yapmayı dener (doğru parola) | "Hesabınız pasif durumda. Lütfen yöneticinizle iletişime geçin." |
| İ-04 | Admin "Kullanıcılar" ekranında kendi hesabını pasifleştirmeyi dener | "Kendi hesabınızı pasifleştiremezsiniz." |
| İ-05 | Bağışçı yeni bağışta miktarı 0 girip kaydeder | "Bağış bilgileri geçersiz. Lütfen işaretli alanları düzeltin." ve alan açıklaması |
| İ-06 | Alıcı yeni talepte geçmiş bir "Gerekli tarih" girip kaydeder | "İhtiyaç talebi bilgileri geçersiz. Lütfen işaretli alanları düzeltin." ve alan açıklaması |
| İ-07 | Admin yeni hesapta 15 karakterden kısa parola girer | "Hesap bilgileri geçersiz. Lütfen işaretli alanları düzeltin." ve parola alanı açıklaması |
| İ-08 | Admin mevcut bir e-postayla (büyük harfle yazılmış olsa da) yeni hesap açmayı dener | "Hesap bilgileri geçersiz. Lütfen işaretli alanları düzeltin." ve "Bu e-posta adresiyle kayıtlı bir hesap var." |
| İ-09 | Aynı demo dosyasıyla iki pencere açılır; iki gönüllü "Açık görevler" listesini açar; birincisi görevi üstlenir; ikincisi listesini yenilemeden aynı görevi üstlenmeyi dener | "Bu işlem tahsisin mevcut durumunda yapılamaz." (iki işlem aynı anda gelirse "Tahsis başka bir işlemle değişti; …") |
| İ-10 | Aynı demo dosyasıyla iki pencerede aynı anda eşleştirme (G-27) | Gerekirse "Veri tabanı şu anda meşgul. Lütfen biraz sonra yeniden deneyin." |

Elle tetiklenmesi zor iletiler otomatik testlerle sınanır: süresi dolmuş tahsis ("Tahsisin süresi dolmuştur; işlem yapılamaz."), başka işlemle
değişen tahsis ("Tahsis başka bir işlemle değişti; …"), başka kurumun teklifi veya teslimatı ("Bu öneri sizin kurumunuzun talebine ait
değil.", "Bu teslimat sizin kurumunuzun talebine ait değil.") ve beklenmeyen hata penceresinin sabit metni.

## 7. Lisans

Uygulama DevExpress WinForms deneme lisansıyla derlenir; derleme DX1000 deneme uyarısı verir. Deneme lisansı süreyle sınırlıdır. Teslim ve sunum tarihinde geçerli bir lisans bulunması proje sahibinin sorumluluğundadır.
