using KampusPortal.Data;
using KampusPortal.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KampusPortal.Controllers
{
    public class EventsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public EventsController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // Index
        public async Task<IActionResult> Index()
        {
            var events = await _context.Events
                .Include(e => e.Club)
                .ToListAsync();
            return View(events);
        }

        // Details
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var eventItem = await _context.Events
                .Include(e => e.Club)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (eventItem == null) return NotFound();

            return View(eventItem);
        }

        // Create (GET)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        public IActionResult Create()
        {
            var clubsQuery = _context.Clubs.AsQueryable();

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                clubsQuery = clubsQuery.Where(c => c.ManagerId == currentUserId);
            }

            // Düzeltme 1: _context.Clubs yerine filtrelenmiş clubsQuery verildi
            ViewBag.Clubs = new SelectList(clubsQuery, "Id", "Name");
            return View();
        }

        // Create (POST)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Event eventItem)
        {
            // Sahiplik kontrolü
            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                var club = await _context.Clubs.FindAsync(eventItem.ClubId);
                if (club == null || club.ManagerId != currentUserId)
                {
                    return Forbid();
                }
            }

            // Düzeltme 3: Yeni etkinlik oluştururken geçmiş tarih engeli
            if (eventItem.EventDate < DateTime.Now)
            {
                ModelState.AddModelError("EventDate", "Etkinlik tarihi geçmiş bir tarih olamaz.");
            }

            if (ModelState.IsValid)
            {
                _context.Events.Add(eventItem);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }

            // Hata olup sayfa tekrar dönerse dropdown'ı filtreli doldur
            var clubsQuery = _context.Clubs.AsQueryable();
            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                clubsQuery = clubsQuery.Where(c => c.ManagerId == currentUserId);
            }
            ViewBag.Clubs = new SelectList(clubsQuery, "Id", "Name", eventItem.ClubId);
            return View(eventItem);
        }

        // Edit (GET)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var eventItem = await _context.Events
                .Include(e => e.Club)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (eventItem == null) return NotFound();

            var clubsQuery = _context.Clubs.AsQueryable();

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                if (eventItem.Club == null || eventItem.Club.ManagerId != currentUserId)
                {
                    return Forbid();
                }
                clubsQuery = clubsQuery.Where(c => c.ManagerId == currentUserId);
            }

            ViewBag.Clubs = new SelectList(clubsQuery, "Id", "Name", eventItem.ClubId);
            return View(eventItem);
        }

        // Edit (POST)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Event eventItem)
        {
            if (id != eventItem.Id) return NotFound();

            // AsNoTracking() kaldırıldı ki mevcut kaydı güvenli şekilde güncelleyebilelim
            var existingEvent = await _context.Events
                .Include(e => e.Club)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (existingEvent == null) return NotFound();

            var clubsQuery = _context.Clubs.AsQueryable();

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);

                // 1. Kontrol: Düzenlenen mevcut etkinlik gerçekten bu yöneticinin kulübüne mi ait?
                if (existingEvent.Club == null || existingEvent.Club.ManagerId != currentUserId)
                {
                    return Forbid();
                }

                // 2. Kontrol: Formdan gönderilen ClubId de bu yöneticinin kulübüne mi ait?
                var targetClub = await _context.Clubs.FindAsync(eventItem.ClubId);
                if (targetClub == null || targetClub.ManagerId != currentUserId)
                {
                    return Forbid();
                }

                clubsQuery = clubsQuery.Where(c => c.ManagerId == currentUserId);
            }

            if (eventItem.EventDate != existingEvent.EventDate && eventItem.EventDate < DateTime.Now)
            {
                ModelState.AddModelError("EventDate", "Etkinlik tarihi geçmiş bir tarih olamaz.");
            }

            if (ModelState.IsValid)
            {
                // Düzeltme 2: _context.Update(eventItem) yerine sadece izin verilen alanlar güncelleniyor
                existingEvent.Title = eventItem.Title;
                existingEvent.Description = eventItem.Description;
                existingEvent.EventDate = eventItem.EventDate;
                existingEvent.Location = eventItem.Location;
                existingEvent.ClubId = eventItem.ClubId;

                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }

            ViewBag.Clubs = new SelectList(clubsQuery, "Id", "Name", eventItem.ClubId);
            return View(eventItem);
        }

        // Delete (GET)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var eventItem = await _context.Events
                .Include(e => e.Club)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (eventItem == null) return NotFound();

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

        // Delete (POST)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var eventItem = await _context.Events
                .Include(e => e.Club)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (eventItem == null) return NotFound();

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                if (eventItem.Club == null || eventItem.Club.ManagerId != currentUserId)
                {
                    return Forbid();
                }
            }

            _context.Events.Remove(eventItem);
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }
    }
}