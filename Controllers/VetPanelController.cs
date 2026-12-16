using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Controllers;

// Veteriner paneli: randevu onaylama/reddetme, muayene notu ve aşı kaydı.
// Hekim yalnızca kendisine alınan randevuları görür ve değiştirir.
[Authorize(Roles = Roles.Veteriner)]
public class VetPanelController : Controller
{
    private const int MaxReasonLength = 250;
    private const int MaxNoteLength = 1000;

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public VetPanelController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    private string CurrentUserId => _userManager.GetUserId(User)!;

    // Yetki kuralı tek yerde: başka hekimin randevusu bu sorguda hiç görünmez (id ile erişilse bile NotFound)
    private IQueryable<Appointment> MyAppointments() =>
        _db.Appointments.Where(a => a.Veterinarian!.UserId == CurrentUserId);

    public async Task<IActionResult> Index()
    {
        var vet = await _db.Veterinarians
            .Include(v => v.Clinic)
            .Include(v => v.Availabilities)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(v => v.UserId == CurrentUserId);
        // Rolü Veteriner olan ama hekim kaydı bulunmayan hesap (ör. kliniği silinmiş)
        if (vet == null) return View("NoProfile");

        var all = await MyAppointments()
            .Include(a => a.Pet).ThenInclude(p => p!.Owner)
            .Include(a => a.Service)
            .AsNoTracking()
            .OrderBy(a => a.StartTime)
            .ToListAsync();

        var tomorrow = DateTime.Today.AddDays(1);
        return View(new VetDashboardViewModel
        {
            Veterinarian = vet,
            Pending = all.Where(a => a.Status == AppointmentStatus.Bekliyor).ToList(),
            Due = all.Where(a => a.Status == AppointmentStatus.Onaylandi && a.StartTime < tomorrow).ToList(),
            Upcoming = all.Where(a => a.Status == AppointmentStatus.Onaylandi && a.StartTime >= tomorrow).ToList(),
            History = all.Where(a => !AppointmentDisplay.IsActive(a.Status))
                         .OrderByDescending(a => a.StartTime).ToList()
        });
    }

    // MUAYENE SAYFASI
    public async Task<IActionResult> Details(int id)
    {
        var model = await LoadExamAsync(id);
        return model == null ? NotFound() : View(model);
    }

    // ONAYLA: Bekliyor -> Onaylandı
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var appointment = await MyAppointments().FirstOrDefaultAsync(a => a.Id == id);
        if (appointment == null) return NotFound();

        if (appointment.Status != AppointmentStatus.Bekliyor)
            TempData["Error"] = "Bu randevu artık onay beklemiyor.";
        else if (appointment.StartTime <= DateTime.Now)
            TempData["Error"] = "Saati geçmiş bir talep onaylanamaz, reddedebilirsiniz.";
        else
        {
            appointment.Status = AppointmentStatus.Onaylandi;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Randevu onaylandı.";
        }
        return RedirectToAction(nameof(Index));
    }

    // REDDET: Bekliyor -> Reddedildi (neden zorunlu, üye görür)
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Reject(int id, string? reason) =>
        CloseWithReasonAsync(id, reason, AppointmentStatus.Bekliyor, AppointmentStatus.Reddedildi, "Randevu reddedildi.");

    // İPTAL: onaylanmış, henüz saati gelmemiş randevu (ör. hekimin acil işi çıktı)
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Cancel(int id, string? reason) =>
        CloseWithReasonAsync(id, reason, AppointmentStatus.Onaylandi, AppointmentStatus.Iptal, "Randevu iptal edildi.");

    // MUAYENEYİ TAMAMLA (tamamlanmış randevuda notu güncellemek için de kullanılır)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(int id, string? note)
    {
        var appointment = await MyAppointments().FirstOrDefaultAsync(a => a.Id == id);
        if (appointment == null) return NotFound();

        note = note?.Trim();
        if (!CanExamine(appointment))
            TempData["Error"] = "Yalnızca onaylanmış ve günü gelmiş bir randevu tamamlanabilir.";
        else if (string.IsNullOrEmpty(note))
            TempData["Error"] = "Muayene notu zorunludur.";
        else if (note.Length > MaxNoteLength)
            TempData["Error"] = $"Muayene notu en fazla {MaxNoteLength} karakter olabilir.";
        else
        {
            appointment.Status = AppointmentStatus.Tamamlandi;
            appointment.ExaminationNote = note;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Muayene notu kaydedildi.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    // AŞI EKLE: hekim yalnızca muayene ettiği (onaylı/tamamlanmış randevusu olan) hayvana aşı işler
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddVaccination(int id, [Bind(Prefix = "NewVaccination")] VaccinationInput input)
    {
        var model = await LoadExamAsync(id);
        if (model == null) return NotFound();

        if (!CanExamine(model.Appointment))
        {
            TempData["Error"] = "Aşı kaydı için onaylanmış ve günü gelmiş bir randevu gerekir.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var pet = model.Appointment.Pet!;
        VaccinationRules.Validate(ModelState, input, pet);
        if (!ModelState.IsValid)
        {
            model.NewVaccination = input;
            return View(nameof(Details), model);
        }

        _db.Vaccinations.Add(new Vaccination
        {
            PetId = pet.Id,
            VaccineName = input.VaccineName.Trim(),
            DateGiven = input.DateGiven.Date,
            NextDueDate = input.NextDueDate?.Date
        });
        await _db.SaveChangesAsync();

        TempData["Success"] = "Aşı kaydı hastanın karnesine eklendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // --- Yardımcı metotlar ---

    // Muayene yapılabilir mi? Onaylı (veya zaten tamamlanmış) ve randevu günü gelmiş olmalı
    public static bool CanExamine(Appointment a) =>
        a.Status is AppointmentStatus.Onaylandi or AppointmentStatus.Tamamlandi
        && a.StartTime.Date <= DateTime.Today;

    private async Task<IActionResult> CloseWithReasonAsync(
        int id, string? reason, AppointmentStatus from, AppointmentStatus to, string successMessage)
    {
        var appointment = await MyAppointments().FirstOrDefaultAsync(a => a.Id == id);
        if (appointment == null) return NotFound();

        reason = reason?.Trim();
        if (appointment.Status != from)
            TempData["Error"] = "Randevunun durumu değişmiş, işlem yapılamadı.";
        else if (to == AppointmentStatus.Iptal && appointment.StartTime <= DateTime.Now)
            TempData["Error"] = "Saati geçmiş bir randevu iptal edilemez.";
        else if (string.IsNullOrEmpty(reason))
            TempData["Error"] = "Neden belirtmek zorunludur.";
        else if (reason.Length > MaxReasonLength)
            TempData["Error"] = $"Neden en fazla {MaxReasonLength} karakter olabilir.";
        else
        {
            appointment.Status = to;
            appointment.StatusReason = "Hekim: " + reason;
            await _db.SaveChangesAsync();
            TempData["Success"] = successMessage;
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<VetExamViewModel?> LoadExamAsync(int id)
    {
        var appointment = await MyAppointments()
            .Include(a => a.Service)
            .Include(a => a.Pet).ThenInclude(p => p!.Owner)
            .Include(a => a.Pet).ThenInclude(p => p!.Vaccinations)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(a => a.Id == id);
        if (appointment == null) return null;

        // Hasta geçmişi: hayvanın hangi hekimde olursa olsun tamamlanmış diğer muayeneleri
        var past = await _db.Appointments
            .Include(a => a.Service)
            .Include(a => a.Veterinarian)
            .Where(a => a.PetId == appointment.PetId && a.Id != id && a.Status == AppointmentStatus.Tamamlandi)
            .OrderByDescending(a => a.StartTime)
            .AsNoTracking()
            .ToListAsync();

        return new VetExamViewModel { Appointment = appointment, PastExams = past };
    }
}
