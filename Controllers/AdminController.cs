using KampusPortal.Data;
using KampusPortal.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KampusPortal.Controllers
{
    // Tek tek action'lara değil, controller'ın en tepesine koyuyoruz
    [Authorize(Roles = Roles.SuperAdmin)]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public AdminController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // Admin Ana Sayfası: Kullanıcılar + Rolleri + Kulüp Yönetici Atama
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var users = await _userManager.Users.OrderBy(u => u.FullName).ToListAsync();
            var userList = new List<UserRoleViewModel>();

            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);
                userList.Add(new UserRoleViewModel
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? "",
                    CurrentRole = roles.FirstOrDefault() ?? Roles.Ogrenci
                });
            }

            var clubs = await _context.Clubs
                .Include(c => c.Manager)
                .OrderBy(c => c.Name)
                .ToListAsync();

            var viewModel = new AdminPanelViewModel
            {
                Users = userList,
                Clubs = clubs,
                ClubManagers = userList.Where(u => u.CurrentRole == Roles.KulupYoneticisi).ToList()
            };

            return View(viewModel);
        }

        // Rol Değiştirme (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeRole(string userId, string newRole)
        {
            // Sadece geçerli rollere izin ver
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

            // Güvenlik kuralı: Admin kendi rolünü düşüremesin
            var currentUserId = _userManager.GetUserId(User);
            if (user.Id == currentUserId && newRole != Roles.SuperAdmin)
            {
                TempData["Error"] = "Kendi Süper Admin rolünüzü düşüremezsiniz.";
                return RedirectToAction(nameof(Index));
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            await _userManager.RemoveFromRolesAsync(user, currentRoles);
            await _userManager.AddToRoleAsync(user, newRole);

            // YENİ: Kullanıcı Kulüp Yöneticisi'nden başka bir role geçiriliyorsa yönettiği kulüpleri boşa çıkar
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
                    await _context.SaveChangesAsync();
                }
            }

            // Teknik rol adını Türkçe görünür ada çeviriyoruz
            var roleDisplayName = newRole switch
            {
                Roles.Ogrenci => "Öğrenci",
                Roles.KulupYoneticisi => "Kulüp Yöneticisi",
                Roles.SuperAdmin => "Süper Admin",
                _ => newRole
            };

            var message = $"{user.FullName} kullanıcısının rolü '{roleDisplayName}' olarak güncellendi. Değişikliğin etkili olması için kullanıcının çıkış yapıp tekrar giriş yapması gerekir.";
            if (removedClubCount > 0)
            {
                message += $" Yönettiği {removedClubCount} kulübün yöneticisi kaldırıldı.";
            }

            TempData["Success"] = message;
            return RedirectToAction(nameof(Index));
        }

        // Kulübe Yönetici Atama (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AssignManager(int clubId, string? managerId)
        {
            var club = await _context.Clubs.FindAsync(clubId);
            if (club == null)
            {
                TempData["Error"] = "Kulüp bulunamadı.";
                return RedirectToAction(nameof(Index));
            }

            // Yöneticiyi kaldırmak isterse (boş seçilirse)
            if (string.IsNullOrEmpty(managerId))
            {
                club.ManagerId = null;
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

            // Güvenlik: Sadece Kulüp Yöneticisi rolündeki bir kullanıcı atanabilir
            if (!await _userManager.IsInRoleAsync(manager, Roles.KulupYoneticisi))
            {
                TempData["Error"] = "Sadece 'Kulüp Yöneticisi' rolündeki kullanıcılar kulübe yönetici olarak atanabilir.";
                return RedirectToAction(nameof(Index));
            }

            club.ManagerId = manager.Id;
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

            // Eğer bir kulübün yöneticisiyse önce o kulübün ManagerId alanını boşalt
            var managedClubs = await _context.Clubs
                .Where(c => c.ManagerId == userId)
                .ToListAsync();
            foreach (var club in managedClubs)
            {
                club.ManagerId = null;
            }

            // Etkinlik kayıtlarını sil
            var registrations = await _context.EventRegistrations
                .Where(r => r.UserId == userId)
                .ToListAsync();
            _context.EventRegistrations.RemoveRange(registrations);

            await _context.SaveChangesAsync();

            var result = await _userManager.DeleteAsync(user);
            if (result.Succeeded)
            {
                TempData["Success"] = $"{user.FullName} hesabı silindi.";
            }
            else
            {
                TempData["Error"] = "Kullanıcı silinirken bir hata oluştu.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}