namespace KampusPortal.Models
{
    public class UserRoleViewModel
    {
        public string UserId { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string CurrentRole { get; set; } = "";
        public bool IsPrimaryAdmin { get; set; }

        // YENİ (Rol Değişimi Kontenjan Temizliği): Öğrencinin yaklaşan etkinlik kayıt sayısını View'daki uyarıya taşır
        public int UpcomingRegistrationCount { get; set; }
    }

    public class AdminPanelViewModel
    {
        public List<UserRoleViewModel> Users { get; set; } = new();
        public List<Club> Clubs { get; set; } = new();
        public List<UserRoleViewModel> ClubManagers { get; set; } = new();
        public List<AuditLog> AuditLogs { get; set; } = new();
    }
}