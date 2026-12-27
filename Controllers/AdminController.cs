using KampusPortal.Data;
using KampusPortal.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KampusPortal.Controllers
{
    [Authorize(Roles = Roles.SuperAdmin)]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;

        public AdminController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IConfiguration configuration)
        {
            _context = context;
            _userManager = userManager;
            _configuration = configuration;
        }

        // Admin Ana Sayfası: Kullanıcılar + Rolleri + Kulüp Yönetici Atama + Son İşlem Kayıtları
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var users = await _userManager.Users.OrderBy(u => u.FullName).ToListAsync();

            // YENİ (Rol Değişimi Kontenjan Temizliği): Her kullanıcının yaklaşan etkinlik kayıt sayısını
            // tek sorguda hesaplar (döngü içinde ayrı ayrı sorgu atıp N+1 oluşturmamak için)
            var upcomingCounts = await _context.EventRegistrations
                .Where(r => r.Event != null && r.Event.EventDate >= DateTime.Now)
                .GroupBy(r => r.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count);

            var userList = new List<UserRoleViewModel>();

            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);
                userList.Add(new UserRoleViewModel
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? "",
                    CurrentRole = roles.FirstOrDefault() ?? Roles.Ogrenci,
                    IsPrimaryAdmin = IsPrimaryAdmin(user.Email),
                    // YENİ (Rol Değişimi Kontenjan Temizliği): Kaydı yoksa 0 döner
                    UpcomingRegistrationCount = upcomingCounts.GetValueOrDefault(user.Id)
                });
            }

            var clubs = await _context.Clubs
                .Include(c => c.Manager)
                .OrderBy(c => c.Name)
                .ToListAsync();

            var auditLogs = await _context.AuditLogs
                .OrderByDescending(a => a.CreatedAt)
                .Take(50)
                .ToListAsync();

            var viewModel = new AdminPanelViewModel
            {
                Users = userList,
                Clubs = clubs,
                ClubManagers = userList.Where(u => u.CurrentRole == Roles.KulupYoneticisi).ToList(),
                AuditLogs = auditLogs
            };

            return View(viewModel);
        }

        // Rol Değiştirme (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeRole(string userId, string newRole)
        {
            var allowedRoles = new[] { Roles.Ogrenci, Roles.KulupYoneticisi, Roles.SuperAdmin };
            if (!allowedRoles.Contains(newRole))
            {
                TempData["Error"] = "Geçersiz rol seçimi.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                TempData["Error"] = "Kullanıcı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            // Ana Admin Koruması
            if (IsPrimaryAdmin(user.Email))
            {
                TempData["Error"] = "Ana Süper Admin hesabının rolü değiştirilemez.";
                return RedirectToAction(nameof(Index));
            }

            // Güvenlik kuralı: Admin kendi rolünü düşüremesin
            var currentUserId = _userManager.GetUserId(User);
            if (user.Id == currentUserId && newRole != Roles.SuperAdmin)
            {
                TempData["Error"] = "Kendi Süper Admin rolünüzü düşüremezsiniz.";
                return RedirectToAction(nameof(Index));
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            var oldRole = currentRoles.FirstOrDefault() ?? Roles.Ogrenci;

            await _userManager.RemoveFromRolesAsync(user, currentRoles);
            await _userManager.AddToRoleAsync(user, newRole);

            // Kulüp Yöneticisi'nden çıkarken yönettiği kulüpleri boşa çıkar
            var removedClubCount = 0;
            if (newRole != Roles.KulupYoneticisi)
            {
                var managedClubs = await _context.Clubs
                    .Where(c => c.ManagerId == user.Id)
                    .ToListAsync();

                foreach (var club in managedClubs)
                {
                    club.ManagerId = null;
                }

                if (managedClubs.Any())
                {
                    removedClubCount = managedClubs.Count;
                }
            }

            // YENİ (Rol Değişimi Kontenjan Temizliği): Öğrenci dışındaki bir role geçildiğinde
            // yalnızca GELECEK etkinlik kayıtlarını silip kontenjanı boşaltır; geçmiş kayıtlar korunur.
            var removedRegistrationCount = 0;
            if (newRole != Roles.Ogrenci)
            {
                var upcomingRegistrations = await _context.EventRegistrations
                    .Include(r => r.Event)
                    .Where(r => r.UserId == user.Id && r.Event != null && r.Event.EventDate >= DateTime.Now)
                    .ToListAsync();

                if (upcomingRegistrations.Any())
                {
                    removedRegistrationCount = upcomingRegistrations.Count;
                    _context.EventRegistrations.RemoveRange(upcomingRegistrations);
                }
            }

            var oldRoleDisplayName = FormatRoleName(oldRole);
            var roleDisplayName = FormatRoleName(newRole);

            var logDetails = $"{user.Email} | {oldRoleDisplayName} → {roleDisplayName}";
            if (removedClubCount > 0)
            {
                logDetails += $" ({removedClubCount} kulübün yöneticiliği kaldırıldı)";
            }
            // YENİ (Rol Değişimi Kontenjan Temizliği): İptal edilen kayıt sayısını Audit Log'a yazar
            if (removedRegistrationCount > 0)
            {
                logDetails += $" ({removedRegistrationCount} gelecek etkinlik kaydı iptal edildi)";
            }

            await AddAuditLogAsync("Rol Değişikliği", "Kullanıcı", user.FullName, logDetails);
            await _context.SaveChangesAsync();

            var message = $"{user.FullName} kullanıcısının rolü '{roleDisplayName}' olarak güncellendi. Değişikliğin etkili olması için kullanıcının çıkış yapıp tekrar giriş yapması gerekir.";
            if (removedClubCount > 0)
            {
                message += $" Yönettiği {removedClubCount} kulübün yöneticisi kaldırıldı.";
            }
            // YENİ (Rol Değişimi Kontenjan Temizliği): Kaç kontenjanın boşaltıldığını ekranda bildirir
            if (removedRegistrationCount > 0)
            {
                message += $" Yaklaşan {removedRegistrationCount} etkinlik kaydı iptal edilip kontenjan boşaltıldı.";
            }

            TempData["Success"] = message;
            return RedirectToAction(nameof(Index));
        }

        // Kulübe Yönetici Atama (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignManager(int clubId, string? managerId)
        {
            var club = await _context.Clubs
                .Include(c => c.Manager)
                .FirstOrDefaultAsync(c => c.Id == clubId);

            if (club == null)
            {
                TempData["Error"] = "Kulüp bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            var oldManagerText = club.Manager != null
                ? $"{club.Manager.FullName} ({club.Manager.Email})"
                : null;

            if (string.IsNullOrEmpty(managerId))
            {
                club.ManagerId = null;

                await AddAuditLogAsync(
                    "Yönetici Kaldırma",
                    "Kulüp",
                    club.Name,
                    oldManagerText != null
                        ? $"Kaldırılan yönetici: {oldManagerText}"
                        : "Kulüpte zaten yönetici atanmamıştı"
                );

                await _context.SaveChangesAsync();
                TempData["Success"] = $"{club.Name} kulübünün yöneticisi kaldırıldı.";
                return RedirectToAction(nameof(Index));
            }

            var manager = await _userManager.FindByIdAsync(managerId);
            if (manager == null)
            {
                TempData["Error"] = "Seçilen kullanıcı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            if (!await _userManager.IsInRoleAsync(manager, Roles.KulupYoneticisi))
            {
                TempData["Error"] = "Sadece 'Kulüp Yöneticisi' rolündeki kullanıcılar kulübe yönetici olarak atanabilir.";
                return RedirectToAction(nameof(Index));
            }

            club.ManagerId = manager.Id;

            await AddAuditLogAsync(
                "Yönetici Atama",
                "Kulüp",
                club.Name,
                oldManagerText != null
                    ? $"{oldManagerText} → {manager.FullName} ({manager.Email})"
                    : $"Atanan yönetici: {manager.FullName} ({manager.Email})"
            );

            await _context.SaveChangesAsync();

            TempData["Success"] = $"{club.Name} kulübüne {manager.FullName} yönetici olarak atandı.";
            return RedirectToAction(nameof(Index));
        }

        // Kullanıcı Silme (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(string userId)
        {
            var currentUserId = _userManager.GetUserId(User);
            if (userId == currentUserId)
            {
                TempData["Error"] = "Kendi hesabınızı silemezsiniz.";
                return RedirectToAction(nameof(Index));
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                TempData["Error"] = "Kullanıcı bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            // Ana Admin Koruması
            if (IsPrimaryAdmin(user.Email))
            {
                TempData["Error"] = "Ana Süper Admin hesabı silinemez.";
                return RedirectToAction(nameof(Index));
            }

            var targetName = user.FullName;
            var targetEmail = user.Email ?? "-";

            var managedClubs = await _context.Clubs
                .Where(c => c.ManagerId == userId)
                .ToListAsync();
            foreach (var club in managedClubs)
            {
                club.ManagerId = null;
            }

            var registrations = await _context.EventRegistrations
                .Where(r => r.UserId == userId)
                .ToListAsync();
            _context.EventRegistrations.RemoveRange(registrations);

            await _context.SaveChangesAsync();

            var result = await _userManager.DeleteAsync(user);
            if (result.Succeeded)
            {
                await AddAuditLogAsync(
                    "Kullanıcı Silme",
                    "Kullanıcı",
                    targetName,
                    $"{targetEmail} | Boşaltılan kulüp: {managedClubs.Count}, Silinen kayıt: {registrations.Count}"
                );
                await _context.SaveChangesAsync();

                TempData["Success"] = $"{targetName} hesabı silindi.";
            }
            else
            {
                TempData["Error"] = "Kullanıcı silinirken bir hata oluştu.";
            }

            return RedirectToAction(nameof(Index));
        }

        private static string FormatRoleName(string role) => role switch
        {
            Roles.Ogrenci => "Öğrenci",
            Roles.KulupYoneticisi => "Kulüp Yöneticisi",
            Roles.SuperAdmin => "Süper Admin",
            _ => role
        };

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

        private bool IsPrimaryAdmin(string? email)
        {
            var primaryAdminEmail = _configuration["AdminSeed:Email"];
            return !string.IsNullOrWhiteSpace(primaryAdminEmail)
                && !string.IsNullOrWhiteSpace(email)
                && string.Equals(email.Trim(), primaryAdminEmail.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}