# Veteriner Kliniği Randevu ve Hasta Takip Sistemi

- **Öğrenci No / Ad Soyad:** b241210052 - Nursima Öner
- **Ders Grubu:** 1. Grup A
- **GitHub Bağlantısı:** https://github.com/nursimaonerr/VeterinerKlinik

## İçindekiler

1. [Proje Hakkında](#proje-hakkında)
2. [Özellikler](#özellikler)
3. [Teknolojiler](#teknolojiler)
4. [Kurulum ve Çalıştırma](#kurulum-ve-çalıştırma)
5. [Mimari](#mimari)
6. [Veri Modeli (ER Diyagramı)](#veri-modeli-er-diyagramı)
7. [Randevu Kuralları ve Onay Mekanizması](#randevu-kuralları-ve-onay-mekanizması)
8. [Ekran Görüntüleri](#ekran-görüntüleri)
9. [REST API](#rest-api)
10. [MCP Sunucusu (Yapay Zekâ Entegrasyonu)](#mcp-sunucusu-yapay-zekâ-entegrasyonu)
11. [Güvenlik Önlemleri](#güvenlik-önlemleri)
12. [Bilinen Sınırlamalar](#bilinen-sınırlamalar)
13. [Geliştirme Süreci](#geliştirme-süreci)

## Proje Hakkında

ASP.NET Core MVC ile geliştirilen bu sistem; veteriner kliniklerinin hizmetlerini, hekimlerini,
evcil hayvanların muayene ve aşı geçmişini ve hayvan sahiplerinin randevularını yönetir.
Uygulamanın üç yüzü vardır ve üçü de **aynı servis katmanını** kullanır (iş kuralları tek yerde yazılmıştır):

- **Web arayüzü (MVC):** Üye, Veteriner ve Admin rollerine göre ayrılmış sayfalar.
- **REST API:** DTO döndüren, doğru HTTP durum kodlarını kullanan, LINQ raporları içeren uç noktalar.
- **MCP sunucusu:** İşlevleri bir yapay zekâ asistanına (Claude Desktop, VS Code, MCP Inspector) açan araçlar.

## Özellikler

**Üye (hayvan sahibi)**
- Kayıt olma, giriş yapma
- Evcil hayvan ekleme, düzenleme, silme; fotoğraf yükleme
- Aşı karnesi: aşı ekleme, **düzenleme** ve silme; durum rozetleri (Güncel, Yaklaşıyor, Gecikti, Yenilendi, Tekrar yok)
- Randevu alma: hayvan, klinik, hizmet, hekim ve tarih seçilir; yalnızca boş saatler gösterilir.
  Ayrıca "tarihe göre ara" ile o gün hizmeti veren ve boş saati olan tüm hekimler listelenir.
- Randevularını görme; henüz gerçekleşmemiş randevusunun **saatini değiştirme** (yeni saat de boş saat kurallarıyla
  denetlenir, hekim onayı yeniden gerekir) ya da iptal etme; iptal/red edilmiş randevusunu silme
- Hayvanının muayene geçmişini (hekimin muayene notları) görme

**Veteriner hekim**
- Kendi paneli: onay bekleyen talepler, bugünün randevuları, ileri tarihli onaylı randevular, geçmiş
- Randevuyu **onaylama** ya da nedenini yazarak **reddetme**; onaylı randevuyu iptal etme
- Onaylı ve günü gelmiş randevuyu **muayene notu** (zorunlu, en çok 1000 karakter) yazarak tamamlama
- Hastanın önceki muayenelerini ve aşı karnesini görme; yalnızca muayene ettiği (onaylı ya da tamamlanmış
  randevusu olan) hayvana aşı ekleme

**Admin**
- Klinik, hizmet ve veteriner hekim yönetimi (CRUD)
- Hekim hesabı oluşturma, hekime hizmet atama, haftalık çalışma saatlerini girme
- Tüm hayvanları ve randevuları izleme; gerekirse randevu kaydını silme (onay/red kararı veterinerindir)
- REST API üzerinden LINQ raporları (durum dağılımı, en çok tercih edilen hizmetler, hekim iş yükü, aylık gelir, aşı uyarıları)

**CRUD kapsamı (web arayüzü)**

| Varlık | Ekle | Listele / Oku | Güncelle | Sil | Not |
|---|---|---|---|---|---|
| Klinik | Admin | Admin (API'de herkes) | Admin | Admin | |
| Hizmet | Admin | Admin (API'de herkes) | Admin | Admin | |
| Veteriner hekim | Admin | Admin (API'de herkes) | Admin | Admin | çalışma saatleri ve hizmetleri de düzenlenir |
| Evcil hayvan | Üye | Üye (kendi), Admin | Üye, Admin | Üye, Admin | randevusu olan hayvan silinemez |
| Aşı kaydı | Üye, Admin, Veteriner | Üye (kendi), Admin, Veteriner | Üye, Admin | Üye, Admin | |
| Randevu | Üye | Üye (kendi), Veteriner (kendisine gelen), Admin | Üye: saat değiştirir; Veteriner: onay/red/tamamlama | Admin; Üye: yalnızca iptal/red edilmiş kendi randevusu | iptal = durum güncellemesi |

## Teknolojiler

ASP.NET Core MVC (.NET 10), C#, SQLite, Entity Framework Core (Code First, migration), LINQ,
ASP.NET Core Identity (rol bazlı yetkilendirme), ModelContextProtocol.AspNetCore (MCP),
Bootstrap 5, HTML5/CSS3/JavaScript/jQuery (jQuery Validation).

## Kurulum ve Çalıştırma

Gereksinim: [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/nursimaonerr/VeterinerKlinik.git
cd VeterinerKlinik
dotnet run --launch-profile http
```

Uygulama `http://localhost:5113` adresinde açılır. İlk açılışta veritabanı (SQLite, `veteriner.db`)
migration ile **otomatik oluşturulur** ve örnek veriler eklenir; ayrıca bir kurulum adımı gerekmez.

**Örnek (demo) hesaplar.** Admin hesabı ödev tanımındaki bilgilerle oluşturulur
(`appsettings.json` içindeki `Seed` bölümü). Veteriner ve üye örnek hesaplarının **parolaları depoda
tutulmaz**; ilk açılışta şu iki yoldan biriyle belirlenir:

1. *(Önerilen)* İlk çalıştırmadan **önce**, proje klasöründe kendi parolalarınızı User Secrets'a yazın:

   ```bash
   dotnet user-secrets set "Seed:VetPassword" "<hekim parolası>"
   dotnet user-secrets set "Seed:MemberPassword" "<üye parolası>"
   ```

2. Hiçbir şey yapılmazsa her hesap için **rastgele bir parola üretilir** ve uygulamanın konsol çıktısına
   (`warn: DbSeeder`) yazılır.

| Rol | E-posta | Parola |
|---|---|---|
| Admin | b241210052@sakarya.edu.tr | sau (ödev tanımındaki parola) |
| Veteriner | ayse.vet@klinik.com, mehmet.vet@klinik.com | `Seed:VetPassword` ya da konsoldaki rastgele parola |
| Üye | uye@ornek.com | `Seed:MemberPassword` ya da konsoldaki rastgele parola |

Parolalar yalnızca hesap ilk oluşturulurken (boş veritabanında) uygulanır. Kayıt sayfasından kayıt olan kullanıcılar
kendi parolalarını belirler.

Kayıt sayfasından kayıt olan her kullanıcı **Üye** rolünü alır. Veteriner hesapları yalnızca Admin tarafından
hekim eklenirken oluşturulur.

**Örnek veriler:** "Pati Veteriner Kliniği", 5 hizmet (Muayene, Aşı, Kısırlaştırma, Diş Temizliği,
Tıraş ve Bakım), 2 hekim ve aşı kayıtları olan bir evcil hayvan (Pamuk).

## Mimari

```
Tarayıcı ───────► MVC Controller'ları ──┐
REST istemcisi ─► API Controller'ları ──┼──► Servis katmanı ───► EF Core ───► SQLite
Yapay zekâ ─────► MCP araçları (/mcp) ──┘    (BookingService, AvailabilityCalculator,
                                              VaccineSchedule, VaccinationDto.Card)
```

| Klasör | İçerik |
|---|---|
| `Models/Entities` | Veritabanı varlıkları (Clinic, Service, Veterinarian, Pet, Vaccination, Appointment ...) |
| `Models/ViewModels` | Formlar için görünüm modelleri (varlık doğrudan forma bağlanmaz) |
| `Data` | `ApplicationDbContext`, başlangıç verisi (`DbSeeder`), roller |
| `Booking` | `BookingService`: boş saat hesabı, randevu kaydı, iptal. MVC, API ve MCP ortak kullanır. |
| `Helpers` | `AvailabilityCalculator` (boş saatler), `VaccineSchedule` (aşı durumları), yardımcı sınıflar |
| `Controllers` | MVC controller'ları; `Controllers/Api` altında REST API controller'ları |
| `Api` | DTO'lar, isteklerin doğrulama kuralları ve `Projections` (LINQ dönüşümleri) |
| `Mcp` | MCP araçları ve `/mcp` ucunun kimlik doğrulaması |
| `Views`, `wwwroot` | Razor sayfaları, CSS/JS, yüklenen fotoğraflar (`wwwroot/uploads`, depoya girmez) |

## Veri Modeli (ER Diyagramı)

![ER Diyagramı](docs/er-diyagrami.png)

Aynı diyagramın metin hâli (GitHub'da otomatik çizilir):

```mermaid
erDiagram
    APPLICATION_USER ||--o{ PET : "sahip"
    APPLICATION_USER |o--o| VETERINARIAN : "hekim hesabı"
    CLINIC ||--o{ SERVICE : "sunar"
    CLINIC ||--o{ VETERINARIAN : "çalıştırır"
    VETERINARIAN ||--o{ VET_AVAILABILITY : "çalışma saatleri"
    VETERINARIAN ||--o{ VETERINARIAN_SERVICE : "verir"
    SERVICE ||--o{ VETERINARIAN_SERVICE : "verilir"
    PET ||--o{ VACCINATION : "aşı kaydı"
    PET ||--o{ APPOINTMENT : "randevu"
    SERVICE ||--o{ APPOINTMENT : "hizmet"
    VETERINARIAN ||--o{ APPOINTMENT : "hekim"

    APPLICATION_USER {
        string Id PK
        string FullName
        string Email
        string PasswordHash
    }
    CLINIC {
        int Id PK
        string Name
        string Address
        string Phone
        time OpenTime
        time CloseTime
    }
    SERVICE {
        int Id PK
        int ClinicId FK
        string Name
        string Description
        int DurationMinutes
        decimal Price
    }
    VETERINARIAN {
        int Id PK
        int ClinicId FK
        string UserId FK
        string FullName
        string Specialties
    }
    VETERINARIAN_SERVICE {
        int VeterinarianId PK
        int ServiceId PK
    }
    VET_AVAILABILITY {
        int Id PK
        int VeterinarianId FK
        int DayOfWeek
        time StartTime
        time EndTime
    }
    PET {
        int Id PK
        string OwnerId FK
        string Name
        string Species
        string Breed
        date BirthDate
        double WeightKg
        string PhotoPath
    }
    VACCINATION {
        int Id PK
        int PetId FK
        string VaccineName
        date DateGiven
        date NextDueDate
    }
    APPOINTMENT {
        int Id PK
        int PetId FK
        int ServiceId FK
        int VeterinarianId FK
        datetime StartTime
        datetime EndTime
        int DurationMinutes
        decimal Price
        string Status
        string ExaminationNote
        string StatusReason
        datetime CreatedAt
    }
```

Notlar:
- Roller (Admin, Veteriner, Uye) ASP.NET Core Identity'nin kendi tablolarında tutulur; diyagramı sade tutmak için gösterilmemiştir.
- `VETERINARIAN_SERVICE`, hekim ile hizmet arasındaki çoka-çok ilişkinin ara tablosudur.
- `VETERINARIAN.UserId` boş olabilir; dolu ise hekimin giriş yapabildiği hesabı gösterir.
- Randevu, oluşturulduğu andaki **süre ve ücreti** kendi üzerinde saklar; hizmet sonradan değişse bile geçmiş kayıtlar bozulmaz.

## Randevu Kuralları ve Onay Mekanizması

**Boş saat hesabı** (`AvailabilityCalculator`, `BookingService`):
- Saatler 15 dakikalık adımlarla üretilir; hizmetin **tamamı** hekimin o günkü çalışma aralığına sığmalıdır.
- Geçmiş saatler listelenmez; en fazla bugünden itibaren 30 gün sonrası için randevu alınabilir.
- Hekimin başka randevusu olan saatler dolu sayılır. Aynı hayvan aynı anda iki yerde olamayacağı için
  **hayvanın** kendi diğer randevuları da dolu sayılır.
- İptal edilen ve reddedilen randevular saati yeniden boşa çıkarır.
- Kayıt anında seçilen saat, sunucuda yeniden hesaplanan boş saatler arasında aranır; istemciden gelen hiçbir
  değere güvenilmez. Aynı anda iki isteğin aynı saati almasını bir kilit önler.

**Onay mekanizması:** Üyenin aldığı randevu **"Bekliyor"** durumunda başlar. Randevuyu **ilgili veteriner hekim onaylar
ya da nedenini yazarak reddeder** (Veteriner paneli). Admin randevuları yalnızca izler, onay/red yapmaz.
Muayene sonrası hekim randevuyu muayene notuyla **"Tamamlandı"** yapar.

```
Bekliyor ──► Onaylandı ──► Tamamlandı (günü geldikten sonra, muayene notu zorunlu)
   │              ├────────► İptal (hekim)
   │              └────────► İptal (üye, randevu saatinden önce)
   ├────────────► Reddedildi (hekim, neden yazılır)
   └────────────► İptal (üye, randevu saatinden önce)
```

## Ekran Görüntüleri

**Genel (giriş yapmadan)**

| Ana sayfa | Giriş | Kayıt |
|---|---|---|
| ![Ana sayfa](docs/ekran-goruntuleri/01-ana-sayfa.png) | ![Giriş](docs/ekran-goruntuleri/02-giris.png) | ![Kayıt](docs/ekran-goruntuleri/03-kayit.png) |

**Admin**

| Yönetim paneli | Klinikler |
|---|---|
| ![Yönetim paneli](docs/ekran-goruntuleri/04-admin-panel.png) | ![Klinikler](docs/ekran-goruntuleri/05-klinikler.png) |

| Hizmetler | Veteriner hekimler |
|---|---|
| ![Hizmetler](docs/ekran-goruntuleri/06-hizmetler.png) | ![Veteriner hekimler](docs/ekran-goruntuleri/07-veterinerler.png) |

Hekim çalışma saatleri:

![Hekim çalışma saatleri](docs/ekran-goruntuleri/08-hekim-calisma-saatleri.png)

**Üye**

| Evcil hayvanlarım | Aşı karnesi ve muayene geçmişi |
|---|---|
| ![Evcil hayvanlarım](docs/ekran-goruntuleri/09-hayvanlarim.png) | ![Aşı karnesi](docs/ekran-goruntuleri/10-asi-karnesi.png) |

Randevu alma (tarihe göre uygun hekimler ve boş saatler):

![Randevu al: uygun hekimler](docs/ekran-goruntuleri/11-randevu-al-uygun-hekimler.png)

![Randevu al: saat seçimi](docs/ekran-goruntuleri/12-randevu-al-saat-secimi.png)

Randevularım:

![Randevularım](docs/ekran-goruntuleri/13-randevularim.png)

**Veteriner hekim**

Veteriner paneli (onay bekleyen talepler, onaylı ve geçmiş randevular):

![Veteriner paneli](docs/ekran-goruntuleri/14-veteriner-paneli.png)

| Randevu detayı (onay / red) | Tamamlanmış randevu: muayene notu ve aşı ekleme |
|---|---|
| ![Randevu detayı](docs/ekran-goruntuleri/15-randevu-onay-red.png) | ![Muayene notu](docs/ekran-goruntuleri/16-muayene-notu-asi-ekleme.png) |

## REST API

Tüm uç noktalar `/api` altındadır. Kimlik doğrulama çerezle yapılır: önce `POST /api/auth/login` ile giriş yapılır,
dönen çerez sonraki isteklerde gönderilir. API **entity yerine DTO** döndürür (ilişkili varlıkların döngüye girmesini
ve şifre özeti gibi alanların sızmasını önler) ve doğru HTTP durum kodlarını kullanır. JSON'daki durumlar sayı yerine
okunur metindir (`"status": "Bekliyor"`).

| Uç nokta | Yetki | Açıklama |
|---|---|---|
| `POST /api/auth/login`, `GET /api/auth/me` | herkes / giriş yapmış | JSON ile giriş, mevcut kullanıcı |
| `GET /api/clinics`, `GET /api/clinics/{id}` | herkes | Klinik listesi ve detayı |
| `POST/PUT/DELETE /api/clinics` | Admin | Klinik ekle, güncelle, sil |
| `GET /api/services?clinicId=&q=&maxPrice=` | herkes | Hizmetleri filtrele |
| `POST/PUT/DELETE /api/services` | Admin | Hizmet yönetimi |
| `GET /api/veterinarians?clinicId=&serviceId=` | herkes | Hekim listesi |
| `GET /api/veterinarians/available?serviceId=&date=` | herkes | O gün hizmeti veren ve boş saati olan hekimler |
| `GET /api/veterinarians/{id}/slots?serviceId=&date=` | herkes | Tek hekimin boş saatleri |
| `GET /api/pets`, `/api/pets/{id}`, `/api/pets/{id}/vaccinations` | Üye (kendi), Admin (hepsi) | Hayvanlar ve aşı karnesi |
| `GET /api/appointments?status=&from=&to=` | giriş yapmış | Rolüne göre görünen randevular |
| `POST /api/appointments`, `PUT /api/appointments/{id}`, `POST /api/appointments/{id}/cancel` | Üye | Randevu al, saatini değiştir, iptal et |
| `DELETE /api/appointments/{id}` | Admin (hepsi), Üye (kendi iptal/red edilmişleri) | Randevu kaydını sil (`204`; aktif randevu için `409`) |
| `GET /api/reports/appointments-by-status`, `top-services`, `vet-workload`, `monthly-revenue`, `vaccine-alerts` | Admin | LINQ raporları |

**Durum kodları:** `200 OK`, `201 Created` (+ `Location` başlığı), `204 No Content` (silme), `400 Bad Request`
(doğrulama hatası), `401 Unauthorized` (giriş yok), `403 Forbidden` (rol yetmiyor), `404 Not Found`,
`409 Conflict` (dolu saat, randevusu olan kliniği silme), `415 Unsupported Media Type` (JSON olmayan içerik).
Hatalar standart `ProblemDetails` / `ValidationProblemDetails` biçimindedir.

**LINQ raporları:** `GroupBy`, `Count`, `Sum`, `GroupJoin`, `OrderBy/ThenBy`, `Take`, `Where`, `SelectMany`
işlemlerini gösterir. Gelir raporları yalnızca **tamamlanan** randevulardan hesaplanır. SQLite `decimal` sütunlarda
toplama/sıralamayı veritabanında yapamadığı için para içeren raporlarda gruplama ve toplama bellekte (LINQ to Objects) yapılır.

### Örnek istek ve yanıtlar

Yanıtlar kısaltılmıştır. Tarihler örnek veridendir.

**1) Klinikleri listele: `200 OK`**

```bash
curl http://localhost:5113/api/clinics
```
```json
[{"id":1,"name":"Pati Veteriner Kliniği","address":"Serdivan / Sakarya","phone":"02640000000",
  "openTime":"09:00:00","closeTime":"18:00:00","serviceCount":5,"veterinarianCount":2}]
```

**2) O gün müsait hekimler: `200 OK`**

```bash
curl "http://localhost:5113/api/veterinarians/available?serviceId=1&date=2026-12-21"
```
```json
[{"id":1,"fullName":"Dr. Ayşe Yılmaz","specialties":"Küçük hayvan, Dermatoloji",
  "freeSlotCount":28,"firstFreeSlot":"2026-12-21T09:00:00",
  "slots":["2026-12-21T09:00:00","2026-12-21T10:00:00","2026-12-21T10:15:00", "..."]}]
```

**3) Giriş yapıp randevu al: `201 Created`**

```bash
curl -c cerez.txt -X POST http://localhost:5113/api/auth/login \
  -H "Content-Type: application/json" -d '{"email":"uye@ornek.com","password":"<üye parolası>"}'

curl -i -b cerez.txt -X POST http://localhost:5113/api/appointments \
  -H "Content-Type: application/json" \
  -d '{"petId":1,"serviceId":1,"veterinarianId":1,"start":"2026-12-22T14:00:00"}'
```
```
HTTP/1.1 201 Created
Location: http://localhost:5113/api/appointments/8
```
```json
{"id":8,"startTime":"2026-12-22T14:00:00","endTime":"2026-12-22T14:30:00","durationMinutes":30,"price":500.0,
 "status":"Bekliyor","petId":1,"petName":"Pamuk","serviceId":1,"serviceName":"Muayene",
 "veterinarianId":1,"veterinarianName":"Dr. Ayşe Yılmaz","clinicName":"Pati Veteriner Kliniği"}
```

**4) Aynı saati tekrar almayı dene: `409 Conflict`**

```json
{"title":"Saat uygun değil","status":409,
 "detail":"Seçilen saat dolu, geçmişte, çalışma saati dışında ya da 30 günden uzakta."}
```

**5) Geçersiz istek: `400 Bad Request`**

```json
{"title":"One or more validation errors occurred.","status":400,
 "errors":{"PetId":["Geçerli bir hayvan numarası giriniz."]}}
```

**6) Yetki hataları**

| İstek | Sonuç |
|---|---|
| Giriş yapmadan `GET /api/pets` | `401 Unauthorized` |
| Üye olarak `POST /api/clinics` | `403 Forbidden` |
| `GET /api/clinics/999` | `404 Not Found` |

**7) Admin raporu: `GET /api/reports/top-services?top=3`**

```json
[{"serviceId":1,"serviceName":"Muayene","appointments":4,"revenue":0},
 {"serviceId":2,"serviceName":"Aşı","appointments":1,"revenue":350.0}]
```

## MCP Sunucusu (Yapay Zekâ Entegrasyonu)

Uygulama, resmî `ModelContextProtocol.AspNetCore` paketiyle bir MCP sunucusu içerir. Uç nokta:
**`http://localhost:5113/mcp`** (Streamable HTTP). Araçlar MVC sayfaları ve REST API ile **aynı servisleri** kullanır:
boş saat ve randevu kaydı `BookingService`'ten, aşı karnesi `VaccinationDto.Card`'dan gelir. Araç sınıfı
(`Mcp/VeterinerTools.cs`) yalnızca "kim çağırıyor, yetkisi var mı, sonucu nasıl anlatayım" kısmını yapar.

### Araçlar

| Araç | Tür | Kim kullanır | Açıklama |
|---|---|---|---|
| `hizmetleri_listele(klinikId?)` | okuma | giriş yapmış herkes | Hizmetler ve numaraları |
| `uygun_saatler(hizmetId, tarih, hayvanAdi?)` | okuma | giriş yapmış herkes | O gün boş saati olan hekimler ve saatler |
| `asi_takvimi(hayvanAdi)` | okuma | Üye (kendi hayvanları), Admin | Yaklaşan ve geçmiş aşılar |
| `randevu_olustur(hizmetId, hekimId, baslangic, hayvanAdi)` | **yazma** | Üye | "Bekliyor" durumunda randevu oluşturur; çakışma varsa nedenini ve o günün boş saatlerini açıklar |
| `randevularim(sadeceAktif?)` | okuma | Üye | Kendi randevuları |
| `randevu_iptal(randevuNo)` | **yazma** | Üye | Kendi gerçekleşmemiş randevusunu iptal eder |

### Yetkilendirme

- `/mcp` ucu kimlik doğrulaması olmadan kullanılamaz: istek **`Authorization: Basic base64(e-posta:parola)`** başlığı taşımalıdır.
  Parola sitenin kendi kullanıcı kayıtlarına (Identity) karşı doğrulanır; art arda yanlış denemede hesap geçici kilitlenir.
  Başlıksız ya da yanlış parolalı istek `401` alır. Parola kodda ya da depoda tutulmaz, istemci yapılandırmasında girilir.
- Araçlar yalnızca **çağıran kullanıcının** verisini döndürür: üye başkasının hayvanını, aşı karnesini ya da randevusunu
  göremez ve iptal edemez (var olduğu bile sezdirilmez, "bulunamadı" denir). Rol uygun değilse araç nedenini söyleyerek reddeder.
- MCP oturumu, onu açan kullanıcıya bağlıdır: başka bir kullanıcı aynı oturum numarasını kullanmaya çalışırsa `403` alır.

### Bağlanma (MCP Inspector ile)

Node.js gerekir. Uygulama çalışırken:

```powershell
# Başlık değerini üret (e-posta:parola -> base64)
[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("uye@ornek.com:<üye parolası>"))

# Inspector'ı aç
npx @modelcontextprotocol/inspector
```

Inspector'da **Streamable HTTP** seçilir, adres olarak `http://localhost:5113/mcp` girilir ve
`Authorization: Basic <üretilen değer>` başlığı eklenir. Komut satırından hızlı deneme:

```powershell
npx @modelcontextprotocol/inspector --cli http://localhost:5113/mcp --transport http `
  --method tools/call --tool-name asi_takvimi --tool-arg hayvanAdi=Pamuk `
  --header "Authorization: Basic <üretilen değer>"
```

### Örnek araç çıktıları

`uygun_saatler(hizmetId=1, tarih=2026-12-21)`:

```
2026-12-21 Pazartesi — Muayene (30 dk, 500,00 TL) için uygun hekimler:
• Dr. Ayşe Yılmaz (hekimId=1, Küçük hayvan, Dermatoloji) — 31 boş saat: 09:00, 09:15, 09:30, 09:45, 10:00, ...
```

`asi_takvimi(hayvanAdi=Pamuk)`:

```
Pamuk (Kedi, Van Kedisi, 2 yaşında) — aşı karnesi

YAKLAŞAN AŞILAR:
- Karma Aşı: sonraki doz 2027-01-08 — Yaklaşıyor
- Kuduz Aşısı: sonraki doz 2027-06-08 — Güncel

GEÇMİŞ AŞILAR (yeniden eskiye):
- Kuduz Aşısı: 2026-06-08 tarihinde yapıldı
- Karma Aşı: 2026-01-08 tarihinde yapıldı
```

`randevu_olustur` dolu bir saat için (hata olarak döner ve nedenini açıklar):

```
Randevu oluşturulamadı: seçilen saat dolu (hekimin ya da hayvanın o saatte başka randevusu var) ya da hekimin
çalışma saatleri / hizmet süresi dışında.
2026-12-21 Pazartesi — Muayene (30 dk, 500,00 TL) için uygun hekimler:
• Dr. Ayşe Yılmaz (hekimId=1, ...) — 28 boş saat: 09:00, 09:15, 09:30, 10:30, 10:45, ...
```

### MCP Inspector ekran görüntüleri

Aşağıdaki görüntüler, MCP Inspector'ın `http://localhost:5113/mcp` adresine `uye@ornek.com` hesabıyla
bağlanmış hâlini gösterir.

**1. Araç listesi:** sunucu 6 aracı tanıtır (sarı işaret, isteğe bağlı parametreler için çıkan taşınabilirlik uyarısıdır).

![MCP araç listesi](docs/ekran-goruntuleri/mcp-1-arac-listesi.jpg)

**2. `uygun_saatler` aracı:** `hizmetId=1`, `tarih=2026-12-21` için hekimleri ve boş saatleri döndürür.

![uygun_saatler aracı](docs/ekran-goruntuleri/mcp-2-uygun-saatler.jpg)

**3. `asi_takvimi` aracı:** `hayvanAdi=Pamuk` için yaklaşan ve geçmiş aşıları döndürür.

![asi_takvimi aracı](docs/ekran-goruntuleri/mcp-3-asi-takvimi.jpg)

## Güvenlik Önlemleri

- **Kimlik ve yetki:** ASP.NET Core Identity (parolalar özetlenerek saklanır), çerez ile oturum, `[Authorize(Roles = ...)]` ile rol kontrolü.
- **Veri sahipliği:** Üye yalnızca kendi hayvanlarını ve randevularını görür. Her controller'da "görünür kayıtlar" sorgusu
  tek yerde tanımlıdır; başkasının kaydına `id` ile erişilse bile `404` döner.
- **CSRF:** Tüm MVC form işlemlerinde `[ValidateAntiForgeryToken]`; gövde alan API yazma uçları (giriş, ekleme,
  güncelleme, randevu alma) yalnızca JSON kabul eder, form verisi `415` ile reddedilir.
- **Aşırı veri gönderme (over-posting):** Formlar entity yerine ViewModel'e bağlanır.
- **Doğrulama:** Sunucu tarafında DataAnnotations ile; tarayıcıda jQuery Validation ile (ondalık virgül desteğiyle).
- **Fotoğraf yükleme:** Yalnızca `.jpg`, `.jpeg`, `.png`, `.webp`, en çok 2 MB; dosya adı sunucuda üretilir.
- **XSS:** Razor çıktıyı kodlar; sayfadaki JavaScript veriyi `textContent` ile yazar.
- **Tutarlılık:** Hekim ve kullanıcı hesabı birlikte oluşturulurken veritabanı işlemi (transaction) kullanılır.
- **Parola ve anahtarlar:** Depoda API anahtarı ya da bağlantı sırrı yoktur. Veteriner ve üye demo parolaları kodda
  ya da yapılandırma dosyasında tutulmaz; User Secrets'tan okunur, tanımlı değilse rastgele üretilir. Depodaki tek
  parola, ödev tanımının verdiği admin parolasıdır (`sau`). Veritabanı yerel bir SQLite dosyasıdır ve `.gitignore`
  ile depoya alınmaz.

## Bilinen Sınırlamalar

- **Tek sunucu:** Aynı saatin iki kez alınmasını önleyen kilit uygulamanın belleğindedir; birden fazla sunucuda çalıştırılırsa
  veritabanı düzeyinde bir kısıt gerekir.
- **MCP kimlik doğrulaması (Basic)** yalnızca yerel (`http://localhost`) kullanımda güvenlidir. Gerçek bir sunucuda
  mutlaka **HTTPS** arkasında çalıştırılmalı, tercihen OAuth gibi bir yönteme geçilmelidir.
- **Zaman dilimi:** Randevu saatleri sunucunun yerel saatine göre yorumlanır.
- **Bildirim yok:** Randevu onay/red durumu üyeye e-posta ile bildirilmez; üye "Randevularım" sayfasından görür.
- MCP Inspector'da isteğe bağlı parametreler için "taşınabilirlik" uyarısı görülebilir (parametreler boş değer kabul eder);
  araçların çalışmasını etkilemez.

## Geliştirme Süreci

Proje 10 günde, her gün bir parça olacak şekilde geliştirilmiştir; commit geçmişi bu planı izler.

| Gün | Konu |
|---|---|
| 1 | Proje iskeleti, varlıklar, DbContext, Identity ve başlangıç verisi |
| 2 | Kayıt, giriş, rol bazlı menü ve ana sayfa |
| 3 | Admin paneli, klinik ve hizmet yönetimi (CRUD) |
| 4 | Veteriner hekim yönetimi, hizmet atama ve çalışma saatleri |
| 5 | Evcil hayvan kayıtları, fotoğraf yükleme ve aşı karnesi |
| 6 | Randevu alma, listeleme, iptal (saat değiştirme ve silme sonradan eklendi) |
| 7 | Veteriner paneli, randevu onay/red ve muayene notu |
| 8 | REST API, LINQ raporları ve ortak randevu servisi |
| 9 | MCP sunucusu (6 araç, Basic kimlik doğrulama) |
| 10 | README raporu, ER diyagramı ve ekran görüntüleri |
