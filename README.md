# DailyBudget

DailyBudget, gelir ve giderleri günlük hayatta kolayca takip edebilmek için
geliştirdiğim kişisel bütçe uygulaması. Amaç yalnızca yapılan harcamaları
listelemek değil; hesapları, bütçeleri, düzenli ödemeleri ve birikim hedeflerini
de aynı yerde tutup paranın nereye gittiğini daha anlaşılır hale getirmek.

## Neler yapabiliyor?

- E-posta ile hesap oluşturma, e-posta doğrulama, oturum açma ve şifre yenileme.
- Birden fazla finansal hesap tanımlama; hesap türü ve para birimine göre
  bakiyeleri takip etme.
- Gelir, gider ve varlık hareketleri kaydetme; hesaplar arasında para aktarımı
  yapma.
- Harcamaları kategorilere ayırma ve yalnızca kendi bütçesinde geçerli olan
  kategoriler oluşturma.
- Kategorilere haftalık veya aylık harcama bütçeleri koyma; kullanılmayan
  bütçenin sonraki döneme aktarılmasını seçme.
- Birikim hedefleri tanımlama, hedef tutarı ve birikmiş miktarı izleme.
- Tekrarlanan gelir ve gider kuralları oluşturma. Onay gerektiren kayıtlar
  bekleyenler listesinde incelenebilir.
- Aylık gelir-gider raporlarını görüntüleme; verileri JSON veya CSV olarak dışa
  aktarma.
- Döviz ve altın fiyatlarını IntegrationHub üzerinden sorgulama.
- Renk temasını ve uygulamada kullanılan gösterim para birimini seçme.
- Yönetici hesabıyla da normal bütçe alanını kullanma; sağ üstteki hesap
  menüsünden ayrı yönetim alanını açarak kullanıcı ve yönetici hesaplarını,
  kategori şablonlarını, denetim kayıtlarını ve fiyat hizmetini yönetme.

## Kişisel kategoriler ve yönetim şablonları

Uygulamadaki **Kategoriler** ekranı yalnızca giriş yapan hesabın bütçe
kategorilerini değiştirir. Bu, yönetici hesabı için de geçerlidir: yönetici bu
ekranda yalnızca kendi bütçe çalışma alanındaki kategorileri ekler, düzenler
veya arşivler.

Yönetim alanındaki **Kategori şablonları** ise ayrı bir listedir. Aktif
şablonlar yeni kullanıcı hesapları oluşturulurken başlangıç kategorisi olarak
kopyalanır. Uygulama başlangıcında henüz kategorisi olmayan yönetici çalışma
alanı da aktif şablonlardan başlatılır. Şablon eklemek, düzenlemek veya devre
dışı bırakmak mevcut kullanıcıların ya da yöneticilerin kişisel kategorilerini
değiştirmez; şablonlar kişisel kategorilere canlı biçimde bağlı değildir.

Örnek görünümde eklenen veriler kaydedilmez. Gerçek özet ve raporlar, kendi
hesabında hareket ve bütçe kaydı oluşturdukça doldurulur.

## Mimari ve kullanılan araçlar

Proje, bağımlılıkların merkeze doğru aktığı Onion (katmanlı) mimariye göre
düzenlendi:

- `src/Domain`: bütçe, hesap, kullanıcı ve yönetici gibi temel varlıklar.
- `src/Application`: uygulama servislerinin arayüzleri, DTO'lar ve uygulama
  hataları.
- `src/Infrastructure`: PostgreSQL/EF Core, kimlik doğrulama, e-posta ve piyasa
  verisi entegrasyonları.
- `src/Presentation`: ASP.NET Core API uçları ve `wwwroot` altındaki web
  arayüzü.

Domain katmanı dış araçlara bağlı değildir. Veri erişimi ve harici servisler
Infrastructure'da, HTTP ve arayüz tarafı ise Presentation katmanındadır.
Normal kullanıcı hesapları ve bütçe çalışma alanları `UserDb` veritabanında;
yönetici hesapları ve yönetim verileri `AdminDb` veritabanında tutulur.
Yöneticinin kişisel bütçe kayıtları da `UserDb` içinde, kendi yönetici kimliğiyle
ayrılmış bir çalışma alanındadır. Bütçe API'si hem kullanıcı hem yönetici için
yalnızca oturum sahibinin kimliğiyle çalışır. Ayrı yönetim API'si hesap ve
uygulama yönetimi içindir; diğer kullanıcıların kişisel hareketlerini listelemez.

Uygulama .NET 10, ASP.NET Core, Entity Framework Core, PostgreSQL, Docker Compose
ve düz HTML/CSS/JavaScript kullanır. E-posta gönderimi Brevo, döviz ve altın
fiyatları IntegrationHub üzerinden yapılır.

## Yerelde çalıştırma

### Bilgisayardaki PostgreSQL ile

Gerekenler:

- .NET 10 SDK
- PostgreSQL

Yerel geliştirme ortamında Brevo kullanılmaz. E-posta doğrulama ve şifre
yenileme mesajları gönderilmek yerine `dotnet run` çıktısında önizleme olarak
görünür; içindeki kodu veya bağlantıyı kopyalayıp ekranda kullanabilirsin.

Bu bilgisayarda PostgreSQL bağlantıları ve uygulamanın imza anahtarı .NET User
Secrets içinde hazır. VS Code'da yeni terminal açıp şunu çalıştırman yeterli:

```powershell
dotnet run
```

Komutu proje kökünden başka bir terminalde çalıştırıyorsan:

```powershell
dotnet run --project src\Presentation\DailyBudget.Presentation.csproj
```

Uygulama <http://localhost:5182>, sağlık kontrolü
<http://localhost:5182/health> adresindedir. Geliştirme profili User Secrets
ayarlarını yükler. Veritabanı migration'ları uygulama açılırken kontrol edilir.
Eksik veritabanları, bağlanan PostgreSQL rolünün veritabanı oluşturma yetkisi
varsa otomatik oluşturulur.

Başka bir bilgisayarda önce PostgreSQL bağlantılarını ve uygulama için ayrı,
güçlü bir imza anahtarını User Secrets'a kaydet:

```powershell
dotnet user-secrets set "ConnectionStrings:UserDbConnection" "Host=localhost;Port=5432;Database=dailybudget_user;Username=POSTGRES_KULLANICIN;Password=POSTGRES_PAROLAN" --project src\Presentation\DailyBudget.Presentation.csproj
dotnet user-secrets set "ConnectionStrings:AdminDbConnection" "Host=localhost;Port=5432;Database=dailybudget_admin;Username=POSTGRES_KULLANICIN;Password=POSTGRES_PAROLAN" --project src\Presentation\DailyBudget.Presentation.csproj
dotnet user-secrets set "Auth:SigningKey" "EN_AZ_32_BAYTLIK_GIZLI_ANAHTAR" --project src\Presentation\DailyBudget.Presentation.csproj
```

Yerel e-posta önizlemesindeki bağlantıların doğru adrese gitmesi için uygulama
adresini User Secrets'a ekle. Piyasa verisi ayarı da yerel entegrasyon
özellikleri için kullanılır:

```powershell
dotnet user-secrets set "EmailSettings:PublicAppUrl" "http://localhost:5182" --project src\Presentation\DailyBudget.Presentation.csproj
dotnet user-secrets set "MarketDataApi:BaseUrl" "https://integrationhub-y0m3.onrender.com/" --project src\Presentation\DailyBudget.Presentation.csproj
```

`dotnet run` `.env` dosyasını kendiliğinden okumaz. Bu çalışma şeklinde ayarlar
User Secrets'tan ve geliştirme profilinden alınır. `Development` ortamında
uygulama e-postayı dışarı göndermez; doğrulama kodları ve bağlantılar yalnızca
yerel terminal günlüğünde görünür.

### Docker Compose ile

Kendi PostgreSQL kurulumun yerine Compose'un iki veritabanı konteynerini
kullanmak istersen, proje kökündeki `.env` dosyasını doldur. Yerel Compose
kullanımı için `POSTGRES_PASSWORD`, `Auth__SigningKey` ve
`MarketDataApi__BaseUrl` gereklidir. `.env` geliştirme bilgisayarında kalır ve
Git'e eklenmez.

| Değişken | Ne için kullanılır |
| --- | --- |
| `POSTGRES_USER`, `POSTGRES_PASSWORD` | Compose PostgreSQL konteynerlerinin yerel kullanıcı bilgileri |
| `USER_DB_NAME`, `ADMIN_DB_NAME` | Kullanıcı ve yönetici veritabanlarının adları |
| `USER_DB_PORT`, `ADMIN_DB_PORT` | PostgreSQL portları; varsayılan olarak `5433` ve `5434` |
| `API_PORT` | Web uygulamasının yerel portu; varsayılan `8081` |
| `ASPNETCORE_ENVIRONMENT` | Yerel kullanımda `Development` |
| `Auth__SigningKey` | Bu uygulama için en az 32 baytlık gizli anahtar |
| `EmailSettings__PublicAppUrl` | Yerel web adresi; `http://localhost:8081` |
| `MarketDataApi__BaseUrl` | IntegrationHub adresi |
| `AdminBootstrap__Email`, `AdminBootstrap__Password` | Boş yönetici veritabanında ilk yöneticiyi oluşturmak için |

Compose ortamı `Development` olduğu sürece doğrulama ve şifre yenileme
mesajları konteyner günlüğüne yazılır; dışarı e-posta gönderilmez. İçeriği
görmek için `docker compose logs -f app` komutunu kullan. Brevo yalnızca canlı
`Production` ortamında kullanılır.

Compose'u proje kökünden başlat:

```powershell
docker compose up --build
```

Uygulama <http://localhost:8081>, sağlık kontrolü
<http://localhost:8081/health> adresindedir. Durdurmak için:

```powershell
docker compose down
```

Veritabanı verileri Docker volume'larında tutulur. `docker compose down`
volume'ları silmez.

`AdminBootstrap__Email` ve `AdminBootstrap__Password` yalnızca yönetici hesabı
henüz yoksa yeni hesap oluşturur; mevcut yöneticinin parolasını değiştirmez.
Bu değerleri kaynak koduna veya README'ye koyma.

## Canlıda sitem şu şekilde çalışıyor

Canlı uygulama Render'da Docker Web Service olarak çalışır. Dockerfile proje
kökündedir ve servis `Production` ortamında `8080` portunu dinler. Render `.env`
dosyasını kullanmaz; canlı ayarlar Render servisinin **Environment** bölümünde
tutulur:

| Değişken | Canlıda kullanıldığı yer |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `PORT` | `8080` |
| `ConnectionStrings__UserDbConnection` | Neon kullanıcı veritabanı bağlantısı |
| `ConnectionStrings__AdminDbConnection` | Neon yönetici veritabanı bağlantısı |
| `Auth__SigningKey` | Canlı ortam için ayrı, en az 32 baytlık gizli anahtar |
| `EmailSettings__ApiKey` | Güncel Brevo API anahtarı |
| `EmailSettings__FromEmail` | Brevo'da doğrulanmış gönderici adresi |
| `EmailSettings__FromName` | `DailyBudget` |
| `EmailSettings__PublicAppUrl` | `https://dailybudget-teon.onrender.com` |
| `MarketDataApi__BaseUrl` | `https://integrationhub-y0m3.onrender.com/` |
| `AdminBootstrap__Email`, `AdminBootstrap__Password` | İlk canlı yöneticiyi oluşturmak için |

Canlı kullanıcı ve yönetici verileri Neon'da ayrı veritabanlarında tutulur.
Veritabanı yoksa uygulama `neondb` veya `postgres` bakım veritabanına bağlanıp
oluşturmayı ve migration'ları çalıştırmayı dener; kullanılan Neon rolünün
`CREATE DATABASE` yetkisi olmalıdır.

Render dışarıdan gelen HTTPS isteğini konteynere HTTP olarak iletir. Uygulama
Production'da Render'ın `X-Forwarded-Proto` başlığını işler; böylece güvenli
çerezler ve CSRF kontrolü dışarıdan gelen isteğin HTTPS olduğunu doğru tanır.

## Güvenlik notları

- `.env` yerel gizli ayar dosyasıdır. Git tarafından yok sayılır; GitHub'a
  yükleme veya başkalarıyla paylaşma.
- Canlı sırları Render Environment bölümünde tut; yerel parolaları ve anahtarları
  canlı ortamda tekrar kullanma.
- İlk yönetici oluşturulduktan sonra bootstrap parolasını değiştirmek mevcut
  hesabı etkilemez. Yönetici parolasını değiştirmek için uygulamadaki hesap
  yönetimini kullan.
- E-posta doğrulama ve şifre yenileme için çalışan bir Brevo API anahtarı gerekir.
