using KampusPortal.Data;
using KampusPortal.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KampusPortal.Controllers
{
    public class ClubsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public ClubsController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // Index
        public async Task<IActionResult> Index(string searchString, ClubCategory? categoryFilter)
        {
            ViewBag.Categories = new SelectList(Enum.GetValues(typeof(ClubCategory)), categoryFilter);
            ViewBag.CurrentSearch = searchString;

            var clubsQuery = _context.Clubs.AsQueryable();

            if (!string.IsNullOrEmpty(searchString))
            {
                clubsQuery = clubsQuery.Where(c => c.Name.ToLower().Contains(searchString.ToLower()));
            }

            if (categoryFilter.HasValue)
            {
                clubsQuery = clubsQuery.Where(c => c.Category == categoryFilter.Value);
            }

            var clubs = await clubsQuery.ToListAsync();
            return View(clubs);
        }

        // Details
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var club = await _context.Clubs
                .Include(c => c.Events)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (club == null)
            {
                return NotFound();
            }
            return View(club);
        }

        // Create new club
        [Authorize(Roles = Roles.SuperAdmin)]
        [HttpGet]
        public IActionResult Create()
        {
            return View();
        }

        [Authorize(Roles = Roles.SuperAdmin)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Club club)
        {
            if (ModelState.IsValid)
            {
                _context.Clubs.Add(club);

                // YENİ (Audit Log): Kulüp oluşturma kaydını ekleme işlemiyle aynı SaveChangesAsync içinde yazar
                await AddAuditLogAsync(
                    "Oluşturma",
                    "Kulüp",
                    club.Name,
                    $"Kategori: {club.Category}"
                );

                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(club);
        }

        // Edit
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpGet]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var club = await _context.Clubs.FindAsync(id);
            if (club == null) return NotFound();

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                if (club.ManagerId != currentUserId)
                {
                    return Forbid();
                }
            }

            return View(club);
        }

        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Club club)
        {
            if (id != club.Id) return NotFound();

            // 1. Veritabanındaki GERÇEK kaydı bul (formdan gelen club.ManagerId'ye ASLA güvenme!)
            var existingClub = await _context.Clubs.FindAsync(id);
            if (existingClub == null) return NotFound();

            // 2. Sahiplik kontrolü
            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                if (existingClub.ManagerId != currentUserId)
                {
                    return Forbid();
                }
            }

            if (ModelState.IsValid)
            {
                // YENİ (Audit Log): Hangi alanların değiştiğini karşılaştırmak için eski değerleri saklıyoruz
                var changes = new List<string>();
                if (existingClub.Name != club.Name)
                    changes.Add($"Ad: '{existingClub.Name}' → '{club.Name}'");
                if (existingClub.Category != club.Category)
                    changes.Add($"Kategori: {existingClub.Category} → {club.Category}");
                if (existingClub.Description != club.Description)
                    changes.Add("Açıklama güncellendi");

                // 3. Sadece güncellenmesine izin verdiğin alanları değiştir
                existingClub.Name = club.Name;
                existingClub.Description = club.Description;
                existingClub.Category = club.Category;
                // existingClub.ManagerId'ye dokunmuyoruz!

                // YENİ (Audit Log): Düzenleme kaydını kulüp güncellemesiyle aynı anda kaydeder
                await AddAuditLogAsync(
                    "Düzenleme",
                    "Kulüp",
                    existingClub.Name,
                    changes.Count > 0 ? string.Join(", ", changes) : "Değişiklik yapılmadan kaydedildi"
                );

                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(club);
        }

        // Delete
        [Authorize(Roles = Roles.SuperAdmin)]
        [HttpGet]
        public async Task<ActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var club = await _context.Clubs
                .Include(c => c.Events)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (club == null) return NotFound();

            return View(club);
        }

        [Authorize(Roles = Roles.SuperAdmin)]
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            // YENİ (Audit Log): Silinen kulübe bağlı kaç etkinlik olduğunu log detayına yazmak için Events Include edildi
            var club = await _context.Clubs
                .Include(c => c.Events)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (club != null)
            {
                var eventCount = club.Events.Count;

                // YENİ (Audit Log): Kulüp silinmeden önce snapshot bilgileriyle log satırı eklenir
                await AddAuditLogAsync(
                    "Silme",
                    "Kulüp",
                    club.Name,
                    $"Kategori: {club.Category}, Bağlı etkinlik sayısı: {eventCount}"
                );

                _context.Clubs.Remove(club);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
        }

        // Kulübüm Paneli (Kulüp Yöneticisi)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpGet]
        public async Task<IActionResult> MyClub()
        {
            var currentUserId = _userManager.GetUserId(User);

            var clubsQuery = _context.Clubs
                .Include(c => c.Events)
                    .ThenInclude(e => e.Registrations)
                .AsQueryable();

            // Süper Admin tüm kulüpleri görebilir; Kulüp Yöneticisi sadece kendi kulübünü görür
            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                clubsQuery = clubsQuery.Where(c => c.ManagerId == currentUserId);
            }

            var myClubs = await clubsQuery.ToListAsync();
            return View(myClubs);
        }

        // Etkinlik Katılımcı Listesi (Sadece o kulübün yöneticisi ve Süper Admin)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpGet]
        public async Task<IActionResult> Participants(int? id)
        {
            if (id == null) return NotFound();

            var eventItem = await _context.Events
                .Include(e => e.Club)
                .Include(e => e.Registrations)
                    .ThenInclude(r => r.User)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (eventItem == null) return NotFound();

            // Yetki kontrolü: Başka kulübün yöneticisi URL'den ID değiştirerek katılımcıları göremesin (IDOR koruması)
            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                if (eventItem.Club == null || eventItem.Club.ManagerId != currentUserId)
                {
                    return Forbid();
                }
            }

            return View(eventItem);
        }

        // YENİ (Audit Log): Oturumdaki kullanıcının ad/e-posta snapshot'ını alıp AuditLogs tablosuna ekler.
        // SaveChangesAsync burada çağrılmaz; çağıran action'daki asıl işlemle birlikte tek seferde kaydedilir.
        private async Task AddAuditLogAsync(string action, string targetType, string targetName, string details)
        {
            var currentUser = await _userManager.GetUserAsync(User);

            _context.AuditLogs.Add(new AuditLog
            {
                Action = action,
                TargetType = targetType,
                TargetName = targetName,
                ActorName = currentUser?.FullName ?? User.Identity?.Name ?? "Bilinmeyen Kullanıcı",
                ActorEmail = currentUser?.Email ?? "-",
                Details = details,
                CreatedAt = DateTime.Now
            });
        }
    }
}