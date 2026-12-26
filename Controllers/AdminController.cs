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

            TempData["Success"] = $"{user.FullName} kullanıcısının rolü '{newRole}' olarak güncellendi. Değişikliğin etkili olması için kullanıcının çıkış yapıp tekrar giriş yapması gerekir.";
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
    }
}