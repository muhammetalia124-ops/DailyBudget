# DailyBudget

Kişisel bütçe uygulaması; .NET 10 API, statik web arayüzü ve Onion mimarisi
kullanır.

## Katmanlar

- `src/Domain`: uygulama kuralları ve temel varlıklar.
- `src/Application`: servis sözleşmeleri ve DTO'lar.
- `src/Infrastructure`: PostgreSQL/EF Core, kimlik doğrulama, Brevo ve piyasa
  verisi bağlantıları.
- `src/Presentation`: HTTP API ve `wwwroot` altındaki arayüz.
- `tests`: test projeleri için ayrılmıştır; henüz test projesi içermez.

Bağımlılıklar içe doğrudur: Domain bağımsızdır, Application Domain'i kullanır,
Infrastructure Application ve Domain'i uygular, Presentation bu katmanları
birleştirir.

## Gereksinimler

- .NET 10 SDK
- Kullanıcı ve yönetim verileri için iki PostgreSQL bağlantı dizgesi; uygulama
  eksik veritabanlarını oluşturabilen bir PostgreSQL rolü kullanmalıdır
- Brevo API hesabı
- IntegrationHub piyasa verisi API adresi

Gizli değerleri kaynak koduna veya tarayıcıya koyma. Uygulamayı başlatmadan önce
aşağıdaki yapılandırmayı ortam değişkenleriyle veya güvenli bir secret deposuyla
sağla:

| Ayar | Açıklama |
| --- | --- |
| `ConnectionStrings__UserDbConnection` | Kullanıcı veritabanı bağlantısı |
| `ConnectionStrings__AdminDbConnection` | Yönetim veritabanı bağlantısı |
| `Auth__SigningKey` | En az 32 baytlık imzalama anahtarı |
| `EmailSettings__ApiKey` | Brevo API anahtarı |
| `EmailSettings__FromEmail` | Doğrulanmış gönderici e-posta adresi |
| `EmailSettings__PublicAppUrl` | Kullanıcının e-posta bağlantılarından açacağı uygulama adresi |
| `MarketDataApi__BaseUrl` | IntegrationHub API'nin mutlak HTTP(S) adresi |
| `AdminBootstrap__Email` | İlk yönetici hesabının e-posta adresi |
| `AdminBootstrap__Password` | İlk yönetici hesabının başlangıç parolası |
| `ASPNETCORE_ENVIRONMENT` | Canlı ortamda `Production` |
| `PORT` | Render'ın uygulamaya yönlendirdiği port; aşağıdaki dağıtım ayarlarına bak |

`Auth__Issuer`, `Auth__Audience` ve `EmailSettings__FromName` isteğe bağlıdır.
Yönetici başlangıç hesabı üretimde zorunludur. İlk yönetici eklendikten sonra
başlangıç parolasını değiştirmek mevcut hesabı güncellemez; parolayı uygulama
üzerinden değiştir.

## Çalıştırma

### Docker Compose ile yerel çalışma

Docker Desktop/Docker Compose yüklüyse:

```powershell
# .env içindeki yerel PostgreSQL parolasını, anahtarları, e-posta ve yönetici ayarlarını gir.
docker compose up --build
```

Uygulama `http://localhost:8081` adresinde, PostgreSQL veritabanları ise yerelde
5433 ve 5434 portlarında açılır. Bu portlar, makinede kurulu PostgreSQL'in 5432
portuyla çakışmaması için ayrıdır. Veriler Docker named volume'larında saklanır.
`.env` içindeki `MarketDataApi__BaseUrl` canlı IntegrationHub adresini kullanır.
Yerel IntegrationHub Compose kurulumu varsayılan 8080 portunda çalışıyorsa bu
değeri `http://host.docker.internal:8080/` olarak değiştir. `.env` gizli değerler
içerir; Git'e ekleme.

### .NET ile doğrudan yerelde çalıştırma

`.env` dosyası `dotnet run` tarafından kendiliğinden okunmaz. Yerel geliştirmede
`dotnet user-secrets` veya ortam değişkenleriyle `ConnectionStrings`,
`Auth:SigningKey`, `MarketDataApi` ve e-posta ayarlarını tanımla; sonra:

```powershell
dotnet restore
dotnet run --project src\Presentation\DailyBudget.Presentation.csproj
```

PostgreSQL bağlantı dizelerinde kullanıcı ve yönetici için hedef veritabanlarını
belirt. Uygulama, eksik veritabanlarını aynı sunucudaki önce `neondb`, bu
veritabanı yoksa `postgres` üzerinden otomatik oluşturur; bağlantı rolünün
`CREATE DATABASE` yetkisi olmalıdır. Ardından migration'lar uygulanır.
`/health` sağlık kontrolü sağlar.

### Canlıya alma

Dockerfile, .NET 10 uygulamasını `Production` ortamında `8080` portunda dinletir.
Render'da Docker Web Service portunu da `8080` olarak ayarla. Aşağıdaki değerleri
Render Environment bölümüne ekle; Render `.env` dosyasını otomatik yüklemez ve bu
dosyayı Git'e yükleme:

- `ConnectionStrings__UserDbConnection` ve `ConnectionStrings__AdminDbConnection`:
  DailyBudget için ayrı hedef veritabanlarını belirt. Bağlantı rolü
  `CREATE DATABASE` yetkisine sahip olmalı; uygulama eksik veritabanlarını önce
  `neondb`, o yoksa `postgres` üzerinden oluşturup migration'ları çalıştırır.
- `Auth__SigningKey`: en az 32 baytlık, yalnızca DailyBudget için kullanılan gizli
  anahtar.
- `EmailSettings__ApiKey`: Brevo'dan alınan geçerli API anahtarı. Daha önce
  açığa çıkmış anahtarı iptal edip yenisini kullan.
- `EmailSettings__FromEmail`: Brevo'da doğrulanmış gönderici adresi.
- `EmailSettings__PublicAppUrl`: DailyBudget'in kendi herkese açık HTTPS adresi;
  e-posta doğrulama ve parola bağlantıları bu adrese gider.
- `MarketDataApi__BaseUrl`: IntegrationHub'ın canlı adresi:
  `https://integrationhub-y0m3.onrender.com/`
- `AdminBootstrap__Email` ve `AdminBootstrap__Password`: DailyBudget'in ilk
  yöneticisi için ayrı bilgiler; üretimde ikisi de zorunludur.
- `ASPNETCORE_ENVIRONMENT`: `Production`. Render'da `PORT` ve Web Service portunu
  `8080` olarak ayarla.

Yerel Compose PostgreSQL veritabanlarını canlı veri için kullanma. Neon bağlantı
dizgelerini ve diğer sırları yalnızca Render'ın Environment bölümünde sakla.

## Özellikler

- E-posta doğrulamalı kayıt, giriş, parola yenileme ve oturum yenileme
- Kullanıcı başına hesap, kategori, gelir/gider, transfer, bütçe, hedef ve düzenli
  kayıtlar
- Harcama bütçesinde haftalık/aylık dönem, isteğe bağlı kullanılmayan limit devri
  ve dönem harcaması
- Onay isteyen düzenli kayıtlar için bekleyenler listesi; otomatik kayıtlar
  sunucu arka plan hizmetinde işlenir
- Kullanıcı ve yönetici verileri için ayrı veritabanları; yönetici işlemleri
  denetlenir ve yönetici kişisel hareket kayıtlarını listeleyemez
- IntegrationHub piyasa verisine sunucu tarafından erişim
- CSV/JSON dışa aktarma ve aylık rapor

PostgreSQL bağlantısı ve Brevo/IntegrationHub bilgileri olmadan uçtan uca servis
testi yapılamaz. Şu anda test projeleri bulunmadığından API, kimlik doğrulama,
bütçe devri ve düzenli kayıt akışları için otomatik testler ayrıca eklenmelidir.
