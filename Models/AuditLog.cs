using System.ComponentModel.DataAnnotations;

namespace KampusPortal.Models
{
    // YENİ (Audit Log): Sistemdeki kritik yönetim işlemlerinin geçmişini tutan tablo modeli.
    // Foreign key (Id bağlantısı) yerine metin snapshot tutarız; böylece silinen kullanıcı,
    // kulüp veya etkinlik kayıtlarından sonra bile log satırları bozulmadan kalır.
    public class AuditLog
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(50)]
        public string Action { get; set; } = string.Empty;      // Ör: Oluşturma, Düzenleme, Silme, Rol Değişikliği

        [Required]
        [MaxLength(50)]
        public string TargetType { get; set; } = string.Empty;  // Ör: Kulüp, Etkinlik, Kullanıcı

        [Required]
        [MaxLength(150)]
        public string TargetName { get; set; } = string.Empty;  // İşlem yapılan kulüp / etkinlik / kullanıcı adı

        [Required]
        [MaxLength(100)]
        public string ActorName { get; set; } = string.Empty;   // İşlemi yapan kişinin ad soyad snapshot'ı

        [Required]
        [MaxLength(150)]
        public string ActorEmail { get; set; } = string.Empty;  // İşlemi yapan kişinin e-posta snapshot'ı

        [MaxLength(500)]
        public string Details { get; set; } = string.Empty;     // Değişen alanlar, eski/yeni değer veya ek özet

        public DateTime CreatedAt { get; set; } = DateTime.Now; // Projedeki RegisteredAt ile aynı yerel saat kullanımı
    }
}