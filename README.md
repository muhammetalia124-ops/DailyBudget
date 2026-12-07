# DailyBudget 💸

Kişiye özel bütçe takip uygulaması. Gelir/gider hareketleri, kategoriler, aylık
özet + grafik, altın/döviz birikimleri, e-posta doğrulama ve yönetim paneli.

**Teknoloji:** C# / .NET 10, ASP.NET Core (controller tabanlı Web API), PostgreSQL (EF Core + Npgsql),
Onion (katmanlı) mimari, JWT + refresh token, BCrypt, Brevo HTTP API, Chart.js (vanilla HTML/CSS/JS).
Frontend aynı projeden sunulur; derleme gerektiren araç yoktur.

---

## 1. Proje yapısı (Onion)

```
src/
  DailyBudget.Domain/          # Entity'ler, enum'lar, sabitler (bağımlılık yok)
  DailyBudget.Application/     # DTO'lar, servisler, arayüzler (Domain'e bağlı)
  DailyBudget.Infrastructure/  # EF Core/PostgreSQL, JWT, BCrypt, Brevo, kur servisi
  DailyBudget.Api/             # Controller'lar, auth middleware, seed, wwwroot (arayüz)
```

Bağımlılık yönü: `Api → Infrastructure → Application → Domain`.

Önemli tasarım noktaları:
- **Kullanıcı izolasyonu:** Her bütçe sorgusu, o isteğin girişinden alınan `UserId` ile
  `IUserScopeFactory` üzerinden kapsam içinde çalışır. İstekten gelen kimliğe güvenilmez.
- **Yetki sunucuda:** Misafir yazma işlemleri (`guest_forbidden`) ve admin'in bütçe verisine
  erişimi (403) sunucu tarafında da engellenir; sadece arayüzde değil.
- **Admin bütçe verisi göremez:** Admin servisi/endpoint'leri yalnızca hesap bilgisi ve hazır
  kategori listesi üretir; hareket/birikim/özel kategoriye erişen hiçbir kod yoktur.

---

## 2. Gereksinimler

- [.NET 10 SDK]
- PostgreSQL (local için) veya Neon (canlı için)

---

## 3. Nasıl çalıştırılır (local)

```bash
cd src/DailyBudget.Api
dotnet run
```

> Profilsiz çalıştırmak için: `dotnet run --no-launch-profile`
> `PORT` ortam değişkeni verilirse uygulama o portu dinler (Render için).

Local ayarlar `src/DailyBudget.Api/appsettings.Development.json` dosyasındadır:
geçerli bir yerel PostgreSQL bağlantısı ve geliştirme JWT anahtarı içerir. Yerel bir
PostgreSQL yoksa Madde 4'teki Neon adresini bu dosyaya da koyabilirsiniz.

**Migration tabloları otomatik kurar:** Uygulama her açıldığında `DatabaseInitializer`
çalışır, bekleyen migration'ları uygular, hazır kategorileri ve altın/döviz türlerini
eksikse ekler. İlk admin `AdminSeeder` ile oluşturulur. Elle bir şey kurmanız gerekmez.

> Not: Veritabanı bağlantısı kurulamazsa uygulama **çökmez**; logda hata yazar ve çalışmaya devam eder.

---

## 4. Neon bağlantı adresi nereye yazılır?

**Dosya:** `src/DailyBudget.Api/appsettings.json`

```json
"ConnectionStrings": {
  "DefaultConnection": "Host=ep-....neon.tech;Database=neondb;Username=neondb_owner;Password=CHANGE_ME;SSL Mode=Require;Trust Server Certificate=true;Pooling=true;Maximum Pool Size=10;Timeout=15;Command Timeout=60;Application Name=DailyBudget"
}
```

- Neon panelinden aldığınız bağlantı adresini `DefaultConnection` değerine yazın.
- **SSL zorunlu:** `SSL Mode=Require;Trust Server Certificate=true`.
- **Bağlantı koparsa tekrar deneme:** `EnableRetryOnFailure(5 deneme, 10 sn aralık)` kodda ayarlı.
- **Ortam değişkeniyle de verilebilir** (önerilen):
  - `DefaultConnection` ya da standart `ConnectionStrings__DefaultConnection`
  - Örnek: `ConnectionStrings__DefaultConnection=Host=...;Database=...;Username=...;Password=...;SSL Mode=Require`
- Dosyada gerçek şifre tutulmasın; örnek adres `CHANGE_ME` içerir.

---

## 5. Admin bilgileri nereden değişir?

**Dosya:** `src/DailyBudget.Api/appsettings.json` → `AdminSeed` bölümü:

```json
"AdminSeed": {
  "Email": "admin@dailybudget.local",
  "UserName": "admin",
  "Password": "Admin123!"
}
```

- İlk açılışta bu bilgilerle **doğrulanmış** admin oluşturulur.
- Admin zaten varsa (aynı e-posta veya kullanıcı adı) **tekrar oluşturulmaz**.
- Canlıda mutlaka ortam değişkenleriyle ezin: `AdminSeed__Email`, `AdminSeed__UserName`, `AdminSeed__Password`.

---

## 6. Brevo (e-posta) ayarı nereden yapılır?

**Dosya:** `src/DailyBudget.Api/appsettings.json` → `EmailSettings`:

```json
"EmailSettings": {
  "ApiKey": "",
  "FromEmail": "",
  "FromName": "DailyBudget",
  "PublicAppUrl": "http://localhost:5020",
  "CodeMinutes": 30
}
```

- `ApiKey` ve `FromEmail` doldurulmalı; yoksa **mail gönderilmez, uyarı loglanır, uygulama çökmez**.
- `PublicAppUrl`: e-postalardaki doğrulama/sıfırlama bağlantılarının adresi (canlıda: `https://alanadiniz`).
- `CodeMinutes`: kod geçerlilik süresi (varsayılan 30).
- Gönderim **SMTP değil**, Brevo HTTP API: `POST https://api.brevo.com/v3/smtp/email`.
- **Development ortamında Brevo'ya istek atılmaz.** Kod loglanır ve kayıt yanıtında
  `devVerificationCode` alanı döner. **Production'da bu alan hiç dönmez.**
- Canlıda ortam değişkenleri: `EmailSettings__ApiKey`, `EmailSettings__FromEmail`, `EmailSettings__PublicAppUrl`.

---

## 7. Döviz/altın API ayarı nereden yapılır?

**Dosya:** `src/DailyBudget.Api/appsettings.json` → `ExchangeApi`:

```json
"ExchangeApi": {
  "BaseUrl": "",
  "ApiKey": "",
  "TimeoutSeconds": 10,
  "CacheMinutes": 30
}
```

- `BaseUrl` boşsa güncel kur **çağrılmaz**; birikim ekranı "Güncel kur alınamadı" der ve alış fiyatını gösterir.
- `ApiKey` boş olabilir; doluysa `X-Api-Key` ve `Authorization: Bearer` başlıkları gönderilir.
- **Varsayılan beklenen cevap:** `{ "USD": 35.2, "EUR": 40.1, "GOLD": 3110.5 }`
  (değerler = 1 birimin TL fiyatı; `GOLD` = 1 gram altın).
- API cevabını okuyan **tek yer**: `src/DailyBudget.Infrastructure/Services/ExchangeRateService.cs`
  → `Parse` / `ReadRoot` metodları. *Kendi API yapınıza göre burayı değiştirin.*
  (Türkçe ondalık virgül, `data`/`rates`/`prices` sarmalayıcıları ve dizin biçimi de desteklenir.)
- Cevap `CacheMinutes` boyunca bellekte tutulur; API geçici hata verirse son başarılı değer kullanılır.
- Altın türleri (`GOLD_CEYREK` vb.) kendi fiyatı yoksa gram fiyatından gramajla çevrilir
  (çeyrek = 1.75 gram). Gramajlar: `src/DailyBudget.Domain/Constants/GoldCodes.cs`.

---

## 8. Render'da canlıya alma (ipuçları)

Sizin yapacağınız bir adım, ama uygulama buna hazır:

- Uygulama `PORT` ortam değişkenini dinler ve `0.0.0.0` üzerinden yayın yapar.
- HTTPS yönlendirmesi güvenli; ters vekil (`ForwardedHeaders`) desteklenir.
- Ortam değişkenleri (Render'da Environment sekmesi):
  - `ASPNETCORE_ENVIRONMENT=Production`
  - `ConnectionStrings__DefaultConnection=<Neon adresi>`
  - `Jwt__Key=<en az 32 karakter, sabit bir anahtar>`
  - `EmailSettings__ApiKey`, `EmailSettings__FromEmail`, `EmailSettings__PublicAppUrl`
  - `AdminSeed__Email`, `AdminSeed__UserName`, `AdminSeed__Password`
  - `ExchangeApi__BaseUrl`, `ExchangeApi__ApiKey` (varsa)
- `Jwt:Key` ayarlanmazsa uygulama **geçici bir anahtar üretir ve uyarı basar**; canlıda sabit anahtar verin.

---

## 9. API özeti

| Yol | Metot | Erişim |
| --- | --- | --- |
| `/api/auth/register`, `/login`, `/refresh`, `/logout` | POST | Anonim |
| `/api/auth/verify-email`, `/verify-email/link`, `/resend-verification` | POST/GET | Anonim |
| `/api/auth/forgot-password`, `/reset-password`, `/reset-password/link` | POST | Anonim |
| `/api/auth/me` | GET | Giriş |
| `/api/auth/me/username`, `/me/password`, `/me/delete` | PUT/POST | Normal kullanıcı |
| `/api/transactions` (+ filtre/sayfalama), `/summary` | GET/POST/PUT/DELETE | Kullanıcı (misafir: yalnızca GET, örnek veri) |
| `/api/categories` | GET/POST/PUT/DELETE | Kullanıcı (misafir: yalnızca GET) |
| `/api/assets` | GET/POST/PUT/DELETE | Kullanıcı (misafir: yalnızca GET, örnek kur) |
| `/api/guest/*` | GET | Misafir örnek veri |
| `/api/admin/users`, `/api/admin/template-categories` | GET/POST/PUT/DELETE | Sadece admin |

Misafir isteklerinde `X-Guest-Mode: 1` başlığı taşınır; sunucu yazma işlemlerini reddeder.

---

## 10. Varsayımlar

1. **AdminSeed örnek bilgileri:** `appsettings.json`'daki `admin@dailybudget.local` / `Admin123!` yalnızca örnektir; canlıya almadan önce ortam değişkenleriyle değiştirilmelidir.
2. **"Birikim" hem kategori hem varlık:** Hazır kategoriler arasında "Birikim" kategorisi vardır; ayrıca
   altın/döviz birikimleri ayrı bir varlık ekranıdır. İkisi bağımsızdır.
3. **Altın türleri standart gramajlarla çevrilir** (çeyrek 1.75 g, yarım 3.5 g, tam 7 g, ata/reşat 7.216 g),
   çünkü API varsayılan olarak yalnızca gram fiyatı (`GOLD`) döner. API'niz tam kod dönerse (`GOLD_CEYREK`) o kullanılır.
4. **Access token ömrü** varsayılan 30 dk; süresi dolunca istemci refresh token ile sessizce yeniler
   (refresh token 30 gün, her kullanımda rotasyon). Şifre değişince/hesap pasife alınınca tüm oturumlar kapanır.
5. **3 yanlış şifre → 15 dk kilit** (başarılı girişte sayaç sıfırlanır). Kilitli hesap 423, pasif hesap 403 döner.
6. **Doğrulama kodları** DB'de SHA-256 özetiyle saklanır. **Development** modunda kodun açık hali
   `dev:` önekli olarak saklanır ki cevapta `devVerificationCode` alanı dönebilsin; **Production'da hash saklanır**.
7. **Kod gönderim aralığı:** tekrar gönder için 60 sn beklenir (spam koruması).
8. **Aynı e-posta için bilgi sızdırmama:** "şifremi unuttum" ve "doğrulama tekrar gönder" genel (nötr) cevap verir.
9. **E-posta doğrulama bağlantısı** `PublicAppUrl/verify-email?token=...`, şifre sıfırlama bağlantısı
   `PublicAppUrl/reset-password?token=...` adresini açar; SPA aynı projeden servis edildiği için çalışır.
10. **Admin bütçe verisi göremez:** admin panelinde kullanıcı listesinde yalnızca kullanıcı adı, e-posta,
    rol, durum ve kayıt tarihi görünür; hareket sayısı/tutar gibi alan yoktur.
11. **Hazır kategori kopyası:** Kullanıcı kayıt olunca liste o an kopyalanır; admin sonradan değiştirse mevcut
    kullanıcılar etkilenmez. Admin'in eklediği kullanıcılar da doğrulanmış sayılır ve o anki listeyi alır.
12. **Admin hazır kategori listesi boşsa** ilk açılışta varsayılan 8 kategori eklenir; silinirse yeniden eklenmez.
13. **Para birimi TL**, tutarlar `decimal(18,2)`; miktarlar `decimal(18,4)` (ör. gram altın) olarak saklanır.
14. **Tekrarlayan hareket, bütçe limiti, dışa aktarma** bilinçli olarak eklenmedi.
15. **Frontend:** Chart.js CDN'den yüklenir; CDN ulaşılamazsa grafik yerine "Grafik kütüphanesi yüklenemedi" mesajı görünür (uygulama çöker değil).
