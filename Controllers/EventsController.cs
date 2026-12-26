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

        // Aynı anda sadece 1 kayıt işleminin kontenjan kontrolü ve ekleme yapmasını sağlar
        private static readonly SemaphoreSlim _registerLock = new(1, 1);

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
                .Include(e => e.Registrations)
                .ToListAsync();
            return View(events);
        }

        // Details
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var eventItem = await _context.Events
                .Include(e => e.Club)
                .Include(e => e.Registrations)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (eventItem == null) return NotFound();

            var currentUserId = _userManager.GetUserId(User);
            ViewBag.IsRegistered = currentUserId != null &&
                eventItem.Registrations.Any(r => r.UserId == currentUserId);

            return View(eventItem);
        }

        // Race Condition korumalı kayıt (SemaphoreSlim + Transaction)
        [Authorize(Roles = Roles.Ogrenci)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(int id)
        {
            var currentUserId = _userManager.GetUserId(User);
            if (currentUserId == null) return Challenge();

            await _registerLock.WaitAsync();
            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var eventItem = await _context.Events
                    .Include(e => e.Registrations)
                    .FirstOrDefaultAsync(e => e.Id == id);

                if (eventItem == null) return NotFound();

                // 1. Kontrol: Geçmiş etkinliğe kayıt olunamaz
                if (eventItem.EventDate < DateTime.Now)
                {
                    TempData["Error"] = "Geçmiş bir etkinliğe kayıt olamazsınız.";
                    return RedirectToAction(nameof(Details), new { id });
                }

                // 2. Kontrol: Zaten kayıtlı mı?
                if (eventItem.Registrations.Any(r => r.UserId == currentUserId))
                {
                    TempData["Error"] = "Bu etkinliğe zaten kayıtlısınız.";
                    return RedirectToAction(nameof(Details), new { id });
                }

                // 3. Kontrol: Kontenjan doldu mu?
                if (eventItem.Registrations.Count >= eventItem.Capacity)
                {
                    TempData["Error"] = "Bu etkinliğin kontenjanı dolmuştur.";
                    return RedirectToAction(nameof(Details), new { id });
                }

                var registration = new EventRegistration
                {
                    EventId = id,
                    UserId = currentUserId,
                    RegisteredAt = DateTime.Now
                };

                _context.EventRegistrations.Add(registration);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["Success"] = "Etkinliğe başarıyla kayıt oldunuz!";
            }
            catch (DbUpdateException)
            {
                TempData["Error"] = "Bu etkinliğe zaten kayıtlısınız.";
            }
            finally
            {
                _registerLock.Release();
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        // Sadece Öğrenci rolü kaydını iptal edebilir
        [Authorize(Roles = Roles.Ogrenci)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelRegistration(int id)
        {
            var currentUserId = _userManager.GetUserId(User);
            if (currentUserId == null) return Challenge();

            var registration = await _context.EventRegistrations
                .FirstOrDefaultAsync(r => r.EventId == id && r.UserId == currentUserId);

            if (registration == null)
            {
                TempData["Error"] = "Bu etkinliğe ait bir kaydınız bulunamadı.";
                return RedirectToAction(nameof(Details), new { id });
            }

            _context.EventRegistrations.Remove(registration);
            await _context.SaveChangesAsync();
            TempData["Success"] = "Etkinlik kaydınız iptal edildi.";

            return RedirectToAction(nameof(Details), new { id });
        }

        // "Etkinliklerim" sayfası sadece Öğrenci rolüne özel
        [Authorize(Roles = Roles.Ogrenci)]
        public async Task<IActionResult> MyEvents()
        {
            var currentUserId = _userManager.GetUserId(User);
            var myRegistrations = await _context.EventRegistrations
                .Include(r => r.Event)
                    .ThenInclude(e => e!.Club)
                .Where(r => r.UserId == currentUserId && r.Event!.EventDate >= DateTime.Now)
                .OrderBy(r => r.Event!.EventDate)
                .ToListAsync();

            return View(myRegistrations);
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

            ViewBag.Clubs = new SelectList(clubsQuery, "Id", "Name");
            return View();
        }

        // Create (POST)
        [Authorize(Roles = Roles.SuperAdmin + "," + Roles.KulupYoneticisi)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Event eventItem)
        {
            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                var club = await _context.Clubs.FindAsync(eventItem.ClubId);
                if (club == null || club.ManagerId != currentUserId)
                {
                    return Forbid();
                }
            }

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

            var existingEvent = await _context.Events
                .Include(e => e.Club)
                .Include(e => e.Registrations) // YENİ: Mevcut kayıt sayısını kontrol etmek için
                .FirstOrDefaultAsync(e => e.Id == id);

            if (existingEvent == null) return NotFound();

            var clubsQuery = _context.Clubs.AsQueryable();

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);

                if (existingEvent.Club == null || existingEvent.Club.ManagerId != currentUserId)
                {
                    return Forbid();
                }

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

            // YENİ: Mevcut kayıt sayısından küçük kontenjan girilemez
            if (eventItem.Capacity < existingEvent.Registrations.Count)
            {
                ModelState.AddModelError("Capacity", $"Mevcut kayıt sayısından ({existingEvent.Registrations.Count}) daha küçük bir kontenjan belirleyemezsiniz.");
            }

            if (ModelState.IsValid)
            {
                existingEvent.Title = eventItem.Title;
                existingEvent.Description = eventItem.Description;
                existingEvent.EventDate = eventItem.EventDate;
                existingEvent.Location = eventItem.Location;
                existingEvent.Capacity = eventItem.Capacity;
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