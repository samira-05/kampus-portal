# KampüsPortal — Kampüs Etkinlik ve Kulüp Portalı

Kampüs içi öğrenci kulüplerini keşfetmek, kulüp bilgilerini incelemek ve düzenlenen etkinliklere katılmak amacıyla **ASP.NET Core MVC (.NET 10)** ile geliştirilmiş, rol tabanlı yetkilendirme ve güvenlik odaklı bir web uygulamasıdır.

## Proje Hakkında

KampüsPortal, üniversite öğrencilerinin ilgi alanlarına göre topluluklara ulaşmasını, yaklaşan etkinliklere kontenjan takibiyle kayıt olmasını ve kulüp/sistem yöneticilerinin bu süreçleri yetki sınırları içinde yönetmesini sağlar. Uygulama; ilişkisel veri modeli, ASP.NET Core Identity ve eşzamanlılık/güvenlik kontrollerini temiz bir MVC mimarisiyle birleştirir.

### Temel Özellikler

- **Kulüp Keşfi ve Yönetimi (CRUD):** Öğrenci kulüplerini listeler, kategoriye (`Teknoloji`, `Sanat`, `Spor`, `Sosyal`) ve kulüp adına göre arama/filtreleme imkânı sunar. Süper Admin kulüp oluşturma/silme işlemlerini yaparken Kulüp Yöneticisi yalnızca kendi kulübünü düzenleyebilir.
- **Etkinlik Takibi ve Kontenjan Yönetimi (CRUD):** Kulüplerin düzenlediği atölye, turnuva ve buluşmaları listeler. Öğrenciler yaklaşan etkinliklere kayıt olup kayıtlarını iptal edebilir ve **Etkinliklerim** sayfasından takip edebilir; etkinlik düzenlerken mevcut kayıt sayısının altında kontenjan girilmesi engellenir.
- **Akıllı Tarih ve Doğrulama Kuralları:** Ana sayfada ve öğrenci kayıtlarında geçmiş etkinlikler ayrıştırılır; etkinlik oluşturma/düzenleme formlarında geçmiş tarih seçimi ve eksik alan girişi sunucu tarafı doğrulama kurallarıyla engellenir.
- **Rol Tabanlı Yönetim Panelleri:**
  - **Kulübüm (`MyClub`) ve Katılımcılar (`Participants`):** Kulüp Yöneticisi yalnızca kendi kulübünün etkinliklerini ve katılımcı listesini görüntüleyebilir.
  - **Admin Paneli:** Süper Admin; kullanıcı rollerini yönetebilir, kulübe yönetici atayıp kaldırabilir, kullanıcı silebilir ve **Son İşlem Kayıtları (Audit Log)** tablosunu inceleyebilir.
- **İlişkisel Veri Modeli ve Profil Yönetimi:** Kulüp–etkinlik (`1:N`) ve etkinlik–kullanıcı kayıt ilişkileri kuruludur. Kullanıcılar profil sayfasını görüntüleyebilir; öğrenci ve kulüp yöneticisi hesapları silindiğinde ilişkili kulüp yöneticiliği ve etkinlik kayıtları otomatik temizlenir.
- **Duyarlı (Responsive) Arayüz:** Masaüstü ve mobil ekranlara uyumlu Bootstrap 5 ve Bootstrap Icons bileşenleriyle modern, okunaklı bir kullanıcı deneyimi sunar.

## Roller ve Yetki Matrisi

| İşlem | Öğrenci | Kulüp Yöneticisi | Süper Admin |
| :--- | :---: | :---: | :---: |
| Kulüp ve etkinlikleri görüntüleme / filtreleme | Evet | Evet | Evet |
| Etkinliğe kayıt olma / iptal etme / Etkinliklerim | Evet | Hayır | Hayır |
| Kulüp oluşturma ve silme | Hayır | Hayır | Evet |
| Kulüp düzenleme / `MyClub` / katılımcı listesi | Hayır | Yalnızca kendi kulübü | Tümü |
| Etkinlik oluşturma, düzenleme ve silme | Hayır | Yalnızca kendi kulübü | Tümü |
| Rol değiştirme, yönetici atama, kullanıcı silme | Hayır | Hayır | Evet |
| Son İşlem Kayıtları (Audit Log) görüntüleme | Hayır | Hayır | Evet |

## Güvenlik ve Veri Bütünlüğü

- **Sahiplik Doğrulaması (IDOR Koruması):** Kulüp düzenleme, katılımcı listesi (`Participants`) ve etkinlik işlemlerinde `KulupYoneticisi` rolündeki kullanıcının gerçekten o kulübün `ManagerId` sahibi olup olmadığı sunucu tarafında kontrol edilir; yetkisiz erişimlerde `403 Forbid` döner.
- **Mass-Assignment Koruması:** `ClubsController.Edit` işleminde formdan gelen veri doğrudan veritabanı nesnesine yazılmaz; yalnızca `Name`, `Description` ve `Category` alanları güncellenerek `ManagerId` korunur.
- **Eşzamanlılık (Race Condition) Koruması:** `EventsController.Register` işlemi `SemaphoreSlim` kilidi ve veritabanı transaction'ı içinde çalışır. Geçmiş tarih, mükerrer kayıt ve kontenjan kontrolleri atomik olarak yapılır; ayrıca `(EventId, UserId)` üzerinde **unique index** tanımlıdır.
- **Kimlik ve Form Güvenliği:** Hatalı girişlerde `lockoutOnFailure: true` ile geçici hesap kilitleme, durum değiştiren POST aksiyonlarında `[ValidateAntiForgeryToken]` koruması ve kurucu admin bilgileri için `user-secrets` kullanımı uygulanır.
- **Ana Admin Koruması:** `SeedData` ile aynı `AdminSeed:Email` anahtarından belirlenen kurucu Süper Admin hesabı, başka Süper Adminler tarafından silinemez ve rolü değiştirilemez. Arayüzde **`Ana Admin`** rozetiyle işaretlenir ve sunucu tarafında engellenir. Ayrıca Süper Admin hesapları `/Account/DeleteAccount` üzerinden silinemez.
- **Rol Değişiminde Veri Temizliği:**
  - `KulupYoneticisi` rolünden çıkarılan kullanıcının yönettiği kulüplerin `ManagerId` alanı otomatik boşaltılır.
  - `Ogrenci` dışındaki bir role geçirilen kullanıcının yalnızca **gelecek etkinlik kayıtları** iptal edilerek kontenjan boşaltılır; geçmiş katılım kayıtları korunur. Yaklaşan kaydı varsa işlem öncesi onay penceresi gösterilir.
- **Denetim Günlüğü (`AuditLog`):** Kulüp ve etkinliklerdeki oluşturma/düzenleme/silme işlemleri ile Admin panelindeki rol değiştirme, yönetici atama/kaldırma ve kullanıcı silme işlemleri kayıt altına alınır.
  - Foreign key yerine **metin snapshot** alanları (`ActorName`, `ActorEmail`, `TargetName`, `Action`, `TargetType`, `Details`, `CreatedAt`) tutulduğu için silinen kullanıcı, kulüp veya etkinliklerden sonra da geçmiş bozulmaz.
  - Kayıtlar asıl işlemle aynı `SaveChangesAsync()` içinde yazılarak (kullanıcı silmede `DeleteAsync` başarılıysa) hatalı log oluşması önlenir.
  - Gereksiz yoğunluğu önlemek için öğrenci kayıt/iptal işlemleri log kapsamı dışında tutulur.
  - Admin Paneli en güncel **50 kaydı** işlem türüne göre renkli rozetlerle listeler.

## Kullanılan Teknolojiler

- **Backend:** C#, ASP.NET Core MVC (.NET 10), ASP.NET Core Identity
- **ORM & Veritabanı:** Entity Framework Core (Code-First Migrations), SQLite
- **Frontend:** Razor Views (`.cshtml`), Bootstrap 5, Bootstrap Icons, HTML5, CSS3
- **Sürüm Kontrolü:** Git & GitHub

## Veritabanı Mimarisi

```mermaid
erDiagram
    AspNetUsers ||--o{ Clubs : "yönetir (ManagerId)"
    Clubs ||--o{ Events : "düzenler (ClubId)"
    AspNetUsers ||--o{ EventRegistrations : "kayıt olur (UserId)"
    Events ||--o{ EventRegistrations : "kayıt alır (EventId)"

    AspNetUsers {
        string Id PK
        string FullName
        string Email
    }

    Clubs {
        int Id PK
        string Name
        string Description
        enum Category
        string ManagerId FK "Nullable"
    }

    Events {
        int Id PK
        string Title
        string Description
        datetime EventDate
        string Location
        int Capacity
        int ClubId FK
    }

    EventRegistrations {
        int Id PK
        int EventId FK "Unique(EventId, UserId)"
        string UserId FK "Unique(EventId, UserId)"
        datetime RegisteredAt
    }

    AuditLogs {
        int Id PK
        string Action
        string TargetType
        string TargetName
        string ActorName
        string ActorEmail
        string Details
        datetime CreatedAt
    }
```

> **Not:** `AuditLogs` tablosu bilinçli olarak *Foreign Key* içermez; silinen kullanıcı veya kayıtlardan sonra işlem geçmişinin korunması için snapshot (metin) yapısıyla çalışır.

| Tablo | Alanlar | Açıklama |
| :--- | :--- | :--- |
| **AspNetUsers (`ApplicationUser`)** | Identity alanları + `FullName` | Kayıtlı kullanıcıları tutar. Roller (`Ogrenci`, `KulupYoneticisi`, `SuperAdmin`) Identity rol tablolarındadır. |
| **Clubs** | `Id`, `Name`, `Description`, `Category`, `ManagerId` | Öğrenci kulüplerini tutar. `Category` alanı `enum` (`Teknoloji`, `Sanat`, `Spor`, `Sosyal`) olarak tanımlıdır. |
| **Events** | `Id`, `Title`, `Description`, `EventDate`, `Location`, `Capacity`, `ClubId` | Etkinlik bilgilerini ve kontenjan sınırını tutar. `ClubId` ile ilgili kulübe bağlanır. |
| **EventRegistrations** | `Id`, `EventId`, `UserId`, `RegisteredAt` | Öğrenci–etkinlik kayıtlarını tutar. `(EventId, UserId)` üzerinde **unique index** tanımlıdır. |
| **AuditLogs** | `Id`, `Action`, `TargetType`, `TargetName`, `ActorName`, `ActorEmail`, `Details`, `CreatedAt` | Kritik yönetim işlemlerinin snapshot tabanlı geçmişini saklar. |

## Ekran Görüntüleri

### 1. Ana Sayfa
<img width="1890" height="892" alt="Ekran görüntüsü 2026-12-27 201334" src="https://github.com/user-attachments/assets/cfcc1eb6-d1f2-40a7-8403-902f8d003b64" />

### 2. Kulüpler Sayfası
<img width="1887" height="897" alt="Ekran görüntüsü 2026-12-27 201359" src="https://github.com/user-attachments/assets/cf19983d-5d5b-4ae8-bde2-70294827a781" />

### 3. Kulüp Detayı
<img width="1900" height="890" alt="Ekran görüntüsü 2026-12-27 201551" src="https://github.com/user-attachments/assets/ae30f56c-f48d-4496-a7da-478be70c89dc" />

### 4. Kampüs Etkinlikleri Sayfası
<img width="1882" height="897" alt="Ekran görüntüsü 2026-12-27 201420" src="https://github.com/user-attachments/assets/9ea5b2f1-daf0-4126-bd6a-3be3bb7d8570" />

### 5. Etkinlik Detayı (Öğrenci)
<img width="1901" height="891" alt="Ekran görüntüsü 2026-12-27 201752" src="https://github.com/user-attachments/assets/5e5b84fb-bee5-472d-862f-a77dcdd96174" />

### 6. Etkinliklerim (Öğrenci)
<img width="1896" height="888" alt="Ekran görüntüsü 2026-12-27 201812" src="https://github.com/user-attachments/assets/820800de-4965-4c65-a358-1b734cea06b4" />

### 7. Kulübüm Paneli (Kulüp Yöneticisi)
<img width="1901" height="893" alt="Ekran görüntüsü 2026-12-27 201904" src="https://github.com/user-attachments/assets/ad7fca4a-7a95-4cab-a765-8ab87512276a" />

### 8. Katılımcı Listesi (Kulüp Yöneticisi)
<img width="1910" height="901" alt="Ekran görüntüsü 2026-12-27 201918" src="https://github.com/user-attachments/assets/dc983729-411a-4b39-8362-7ca62e69d4c5" />

### 9. Admin Paneli / Atama İşlemi (Süper Admin)
<img width="1882" height="892" alt="Ekran görüntüsü 2026-12-27 202103" src="https://github.com/user-attachments/assets/dbeccc7d-56f8-43b4-9b3e-2acbd04593b5" />
<img width="1886" height="896" alt="Ekran görüntüsü 2026-12-27 202137" src="https://github.com/user-attachments/assets/22cdfe6b-8697-454f-83e8-3d848077a627" />

### 10. Son İşlem Kayıtları / Audit Log (Süper Admin)
<img width="1881" height="890" alt="Ekran görüntüsü 2026-12-27 202257" src="https://github.com/user-attachments/assets/7e37a327-93f8-43bc-86f5-da584a8e2a5b" />


## Proje Klasör Yapısı

```text
KampusPortal/
├── Controllers/
│   ├── AccountController.cs        # Kayıt, giriş, profil, hesap silme ve çıkış
│   ├── AdminController.cs          # Rol yönetimi, yönetici atama, Ana Admin koruması ve Audit Log
│   ├── ClubsController.cs          # Kulüp CRUD, arama/filtreleme, MyClub ve katılımcı listesi
│   ├── EventsController.cs         # Etkinlik CRUD, Race Condition korumalı kayıt ve MyEvents
│   └── HomeController.cs           # Ana sayfa ve gizlilik görünümü
├── Data/
│   ├── ApplicationDbContext.cs     # EF Core bağlamı, DbSet tanımları ve unique index
│   └── SeedData.cs                 # Varsayılan roller ve user-secrets tabanlı Süper Admin seed
├── Migrations/                     # EF Core şema geçmişi (*.Designer.cs dosyaları dahil)
│   ├── 20261116060800_InitialCreate.cs
│   ├── 20261218162543_AddIdentity.cs
│   ├── 20261220102451_AddClubManager.cs
│   ├── 20261226185140_AddEventCapacityAndRegistration.cs
│   ├── 20261227153052_AddAuditLogs.cs
│   └── ApplicationDbContextModelSnapshot.cs
├── Models/
│   ├── AdminViewModels.cs          # UserRoleViewModel ve AdminPanelViewModel
│   ├── ApplicationUser.cs          # Identity kullanıcı modeli (FullName alanı ile)
│   ├── AuditLog.cs                 # Snapshot tabanlı denetim günlüğü modeli
│   ├── Club.cs                     # Kulüp modeli ve doğrulama kuralları
│   ├── ErrorViewModel.cs           # Hata sayfası modeli
│   ├── Event.cs                    # Etkinlik modeli, kontenjan ve tarih doğrulama kuralları
│   ├── EventRegistration.cs        # Öğrenci–etkinlik kayıt modeli
│   └── Roles.cs                    # Rol sabitleri (Ogrenci, KulupYoneticisi, SuperAdmin)
├── Properties/
│   └── launchSettings.json         # Yerel çalıştırma profili ve port ayarları
├── ViewModels/
│   ├── LoginViewModel.cs           # Giriş formu view modeli
│   └── RegisterViewModel.cs        # Kayıt formu view modeli
├── Views/
│   ├── Account/                    # AccessDenied, Login, Profile, Register
│   ├── Admin/                      # Index (3 bölümlü yönetim paneli)
│   ├── Clubs/                      # Create, Delete, Details, Edit, Index, MyClub, Participants
│   ├── Events/                     # Create, Delete, Details, Edit, Index, MyEvents
│   ├── Home/                       # Index, Privacy
│   ├── Shared/                     # Error, _Layout, _Layout.cshtml.css, _LoginPartial, _ValidationScriptsPartial
│   ├── _ViewImports.cshtml
│   └── _ViewStart.cshtml
├── wwwroot/
│   ├── css/site.css
│   ├── images/kampus-ogrenciler.jpg
│   ├── js/site.js
│   ├── lib/                        # bootstrap, jquery, jquery-validation, jquery-validation-unobtrusive
│   └── favicon.ico
├── appsettings.json
├── appsettings.Development.json
├── KampusPortal.csproj
├── KampusPortal.slnx
├── Program.cs                      # Uygulama yapılandırması, Identity ve servis kayıtları
└── README.md
```

## Kurulum ve Çalıştırma

```powershell
# 1. Depoyu klonla
git clone [https://github.com/samira-05/kampus-portal.git](https://github.com/samira-05/kampus-portal.git)
cd kampus-portal

# 2. Kurucu Süper Admin bilgilerini yerel user-secrets'a tanımla (örnek değerlerdir)
dotnet user-secrets set "AdminSeed:Email" "<admin-epostasi>"
dotnet user-secrets set "AdminSeed:Password" "<guclu-sifre>"

# 3. Veritabanını oluştur ve uygulamayı çalıştır
dotnet ef database update
dotnet run
```

İlk açılışta `SeedData`, üç rolü (`Ogrenci`, `KulupYoneticisi`, `SuperAdmin`) ve `user-secrets` içinde tanımlanan Ana Süper Admin hesabını otomatik olarak oluşturur.
