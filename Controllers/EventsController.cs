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
            // YENİ (Audit Log): Kulüp adını hem yetki kontrolünde hem log detayında tekrar sorgulamadan kullanmak için
            Club? club = null;

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);
                club = await _context.Clubs.FindAsync(eventItem.ClubId);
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
                // YENİ (Audit Log): Süper Admin oluşturuyorsa yukarıdaki blok çalışmadığı için kulüp adını burada alırız
                club ??= await _context.Clubs.FindAsync(eventItem.ClubId);

                _context.Events.Add(eventItem);

                // YENİ (Audit Log): Yeni etkinlik oluşturma kaydı
                await AddAuditLogAsync(
                    "Oluşturma",
                    "Etkinlik",
                    eventItem.Title,
                    $"Kulüp: {club?.Name ?? "-"}, Tarih: {eventItem.EventDate:dd.MM.yyyy HH:mm}, Kontenjan: {eventItem.Capacity}"
                );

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
                .Include(e => e.Registrations)
                .FirstOrDefaultAsync(e => e.Id == id);

            if (existingEvent == null) return NotFound();

            var clubsQuery = _context.Clubs.AsQueryable();
            // YENİ (Audit Log): Etkinliğin kulübü değiştiyse yeni kulüp adını tekrar sorgulamamak için dışarıda tuttuk
            Club? targetClub = null;

            if (User.IsInRole(Roles.KulupYoneticisi) && !User.IsInRole(Roles.SuperAdmin))
            {
                var currentUserId = _userManager.GetUserId(User);

                if (existingEvent.Club == null || existingEvent.Club.ManagerId != currentUserId)
                {
                    return Forbid();
                }

                targetClub = await _context.Clubs.FindAsync(eventItem.ClubId);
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

            if (eventItem.Capacity < existingEvent.Registrations.Count)
            {
                ModelState.AddModelError("Capacity", $"Mevcut kayıt sayısından ({existingEvent.Registrations.Count}) daha küçük bir kontenjan belirleyemezsiniz.");
            }

            if (ModelState.IsValid)
            {
                // YENİ (Audit Log): Eski ve yeni değerleri karşılaştırarak sadece değişen alanları log detayına yazıyoruz
                var changes = new List<string>();
                if (existingEvent.Title != eventItem.Title)
                    changes.Add($"Başlık: '{existingEvent.Title}' → '{eventItem.Title}'");
                if (existingEvent.EventDate != eventItem.EventDate)
                    changes.Add($"Tarih: {existingEvent.EventDate:dd.MM.yyyy HH:mm} → {eventItem.EventDate:dd.MM.yyyy HH:mm}");
                if (existingEvent.Location != eventItem.Location)
                    changes.Add($"Konum: '{existingEvent.Location}' → '{eventItem.Location}'");
                if (existingEvent.Capacity != eventItem.Capacity)
                    changes.Add($"Kontenjan: {existingEvent.Capacity} → {eventItem.Capacity}");
                if (existingEvent.ClubId != eventItem.ClubId)
                {
                    targetClub ??= await _context.Clubs.FindAsync(eventItem.ClubId);
                    changes.Add($"Kulüp: '{existingEvent.Club?.Name ?? "-"}' → '{targetClub?.Name ?? "-"}'");
                }
                if (existingEvent.Description != eventItem.Description)
                    changes.Add("Açıklama güncellendi");

                existingEvent.Title = eventItem.Title;
                existingEvent.Description = eventItem.Description;
                existingEvent.EventDate = eventItem.EventDate;
                existingEvent.Location = eventItem.Location;
                existingEvent.Capacity = eventItem.Capacity;
                existingEvent.ClubId = eventItem.ClubId;

                // YENİ (Audit Log): Düzenleme kaydını etkinlik güncellemesiyle aynı anda kaydeder
                await AddAuditLogAsync(
                    "Düzenleme",
                    "Etkinlik",
                    existingEvent.Title,
                    changes.Count > 0 ? string.Join(", ", changes) : "Değişiklik yapılmadan kaydedildi"
                );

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
                .Include(e => e.Registrations)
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
            // YENİ (Audit Log): Silinen etkinlikteki kayıtlı öğrenci sayısını log detayında görmek için Registrations Include edildi
            var eventItem = await _context.Events
                .Include(e => e.Club)
                .Include(e => e.Registrations)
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

            // YENİ (Audit Log): Etkinlik silinmeden önce snapshot bilgileriyle log satırı eklenir
            await AddAuditLogAsync(
                "Silme",
                "Etkinlik",
                eventItem.Title,
                $"Kulüp: {eventItem.Club?.Name ?? "-"}, Tarih: {eventItem.EventDate:dd.MM.yyyy HH:mm}, Kayıtlı öğrenci: {eventItem.Registrations.Count}"
            );

            _context.Events.Remove(eventItem);
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        // YENİ (Audit Log): Oturumdaki kullanıcının ad/e-posta snapshot'ını alıp AuditLogs tablosuna ekler.
        // SaveChangesAsync burada çağrılmaz; asıl işlemle birlikte tek seferde kaydedilir.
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