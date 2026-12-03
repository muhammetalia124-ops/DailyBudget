# DailyBudget

Kişisel bütçe takip uygulaması. Yerel kullanım ve uygulamanın canlı ortamda nasıl
çalıştığı ayrı ayrı anlatılır.

## Yerelde çalıştırma

### Gerekenler

- Docker Desktop ve Docker Compose
- Brevo API anahtarı ve doğrulanmış gönderici e-postası
- Piyasa verileri için yerel veya canlı IntegrationHub adresi

Proje kökündeki `.env` dosyasına yerel ayarları gir. Bu dosya Git'e eklenmez.

| Değişken | Yerel değer |
| --- | --- |
| `POSTGRES_USER` | `dailybudget` |
| `POSTGRES_PASSWORD` | Yerel PostgreSQL için belirleyeceğin parola |
| `USER_DB_NAME` | `dailybudget_user` |
| `ADMIN_DB_NAME` | `dailybudget_admin` |
| `USER_DB_PORT` | `5433` |
| `ADMIN_DB_PORT` | `5434` |
| `API_PORT` | `8081` |
| `ASPNETCORE_ENVIRONMENT` | `Development` |
| `Auth__SigningKey` | DailyBudget için üretilmiş, en az 32 baytlık gizli anahtar |
| `EmailSettings__ApiKey` | Geçerli Brevo API anahtarı |
| `EmailSettings__FromEmail` | Brevo'da doğrulanmış gönderici |
| `EmailSettings__FromName` | `DailyBudget` |
| `EmailSettings__PublicAppUrl` | `http://localhost:8081` |
| `MarketDataApi__BaseUrl` | Yerel IntegrationHub için `http://host.docker.internal:8080/` |

`Auth__SigningKey` için rastgele bir anahtar üret; daha önce açığa çıkmış Brevo
anahtarını kullanma. IntegrationHub farklı portta çalışıyorsa
`MarketDataApi__BaseUrl` adresini ona göre değiştir. İstersen `.env` dosyasına
`AdminBootstrap__Email` ve `AdminBootstrap__Password` ekleyerek yerel yönetici
hesabını da ilk açılışta oluşturabilirsin.

Proje kökünde çalıştır:

```powershell
docker compose up --build
```

Uygulama <http://localhost:8081>, sağlık kontrolü
<http://localhost:8081/health> adresindedir. Veritabanları 5433 ve 5434
portlarındadır. Migration'lar uygulama açılırken çalışır.

Kapatmak için:

```powershell
docker compose down
```

Docker volume'larını ayrıca silmediğin sürece veritabanı verileri korunur.

## Canlıda sitem şu şekilde çalışıyor

Canlı uygulama Render'da Docker Web Service olarak çalışır. Dockerfile proje
kökündedir ve uygulama `Production` ortamında `8080` portunu dinler. Render
`.env` dosyasını okumaz; aşağıdaki ayarlar Render servisinin **Environment**
bölümünde tutulur:

| Değişken | Canlı değer |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `PORT` | `8080` |
| `ConnectionStrings__UserDbConnection` | Neon'daki `dailybudget_user` veritabanı bağlantısı |
| `ConnectionStrings__AdminDbConnection` | Neon'daki `dailybudget_admin` veritabanı bağlantısı |
| `Auth__SigningKey` | Yalnızca canlı DailyBudget için üretilmiş, en az 32 baytlık gizli anahtar |
| `EmailSettings__ApiKey` | Brevo'dan yenilenmiş API anahtarı |
| `EmailSettings__FromEmail` | Brevo'da doğrulanmış gönderici |
| `EmailSettings__FromName` | `DailyBudget` |
| `EmailSettings__PublicAppUrl` | Render'da oluşan DailyBudget'in kendi `https://dailybudget-teon.onrender.com` adresi |
| `MarketDataApi__BaseUrl` | `https://integrationhub-y0m3.onrender.com/` |
| `AdminBootstrap__Email` | Canlı DailyBudget ilk yöneticisinin e-postası |
| `AdminBootstrap__Password` | Canlı ilk yönetici için güçlü ve ayrı parola |

Render istekleri uygulamaya `8080` portundan iletilir. Neon bağlantılarındaki
hedefler kullanıcı ve yönetim verileri için ayrıdır. Veritabanları yoksa uygulama
`neondb` veya `postgres` üzerinden oluşturup migration'ları çalıştırır; Neon
rolünün `CREATE DATABASE` yetkisi olmalıdır. Canlı yönetici e-posta ve parolası
üretimde zorunludur.

Render dış HTTPS isteğini konteynere HTTP ile iletir. Uygulama Render'da
Production çalışırken `X-Forwarded-Proto` başlığını işler; CSRF ve güvenli
çerezler dış isteği HTTPS olarak tanır. Bu ayar için ayrıca bir değişken girmen
gerekmez.

## Güvenlik

- `.env` dosyasını veya sırları GitHub'a yükleme. Yerel ayarları `.env` içinde,
  canlı ayarları Render Environment bölümünde tut.
- Yerel PostgreSQL veritabanlarını canlı kullanım için bağlama.
- İlk yönetici oluşturulduktan sonra bootstrap parolasını değiştirmek mevcut
  hesabın parolasını değiştirmez; parolayı uygulama içinden güncelle.
