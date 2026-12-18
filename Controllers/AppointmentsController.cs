using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Booking;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Controllers;

// Randevu alma, listeleme, saat değiştirme, iptal ve silme.
// Üye yalnızca kendi hayvanlarının randevularını görür; Admin tüm randevuları okuyabilir.
[Authorize(Roles = Roles.Admin + "," + Roles.Uye)]
public class AppointmentsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly BookingService _booking;

    public AppointmentsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, BookingService booking)
    {
        _db = db;
        _userManager = userManager;
        _booking = booking;
    }

    private string CurrentUserId => _userManager.GetUserId(User)!;
    private bool IsAdmin => User.IsInRole(Roles.Admin);

    // Yetki kuralı tek yerde: üye başkasının randevusunu hiçbir şekilde göremez
    private IQueryable<Appointment> VisibleAppointments() =>
        IsAdmin ? _db.Appointments : _db.Appointments.Where(a => a.Pet!.OwnerId == CurrentUserId);

    // LİSTE: yaklaşan ve geçmiş randevular (ayrım görünümde yapılır)
    public async Task<IActionResult> Index()
    {
        var list = await VisibleAppointments()
            .Include(a => a.Pet).ThenInclude(p => p!.Owner)
            .Include(a => a.Service)
            .Include(a => a.Veterinarian).ThenInclude(v => v!.Clinic)
            .AsNoTracking()
            .AsSplitQuery()
            .OrderBy(a => a.StartTime)
            .ToListAsync();
        return View(list);
    }

    // RANDEVU AL (adım adım seçim sayfası)
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Create([FromQuery] BookingQuery q)
    {
        // Üyenin kendi hayvanları (başkasının hayvanı için randevu alınamaz)
        var pets = await _db.Pets.AsNoTracking()
            .Where(p => p.OwnerId == CurrentUserId).OrderBy(p => p.Name).ToListAsync();
        if (pets.Count == 0)
        {
            TempData["Error"] = "Randevu alabilmek için önce bir evcil hayvan eklemelisiniz.";
            return RedirectToAction("Create", "Pets");
        }

        var vm = new BookingViewModel
        {
            Query = q,
            Pets = pets,
            MinDate = DateTime.Today,
            MaxDate = DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead)
        };

        // Her adımda, bir önceki adımla uyuşmayan seçim temizlenir (ör. klinik değişince eski hizmet geçersiz olur).
        // Adres çubuğuna elle yazılmış rastgele numaralar da böylece etkisiz kalır.
        if (pets.All(p => p.Id != q.PetId)) q.PetId = pets.Count == 1 ? pets[0].Id : null;

        vm.Clinics = await _db.Clinics.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
        if (vm.Clinics.All(c => c.Id != q.ClinicId)) q.ClinicId = vm.Clinics.Count == 1 ? vm.Clinics[0].Id : null;

        if (q.ClinicId != null)
        {
            vm.Services = await _db.Services.AsNoTracking()
                .Where(s => s.ClinicId == q.ClinicId).OrderBy(s => s.Name).ToListAsync();
        }
        if (vm.Services.All(s => s.Id != q.ServiceId)) q.ServiceId = null;
        vm.SelectedService = vm.Services.FirstOrDefault(s => s.Id == q.ServiceId);

        // Hekim listesi: seçilen hizmeti veren VE çalışma saati tanımlı olanlar
        if (vm.SelectedService != null)
        {
            vm.Veterinarians = await _db.Veterinarians.AsNoTracking()
                .Include(v => v.Availabilities)
                .Where(v => v.ClinicId == q.ClinicId
                            && v.VeterinarianServices.Any(vs => vs.ServiceId == q.ServiceId)
                            && v.Availabilities.Any())
                .OrderBy(v => v.FullName)
                .ToListAsync();
        }
        if (vm.Veterinarians.All(v => v.Id != q.VeterinarianId)) q.VeterinarianId = null;

        // Son adım: tarih seçildiyse boş saatleri hesapla
        if (q.Date is { } date && q.PetId != null && q.VeterinarianId != null && vm.SelectedService != null)
        {
            if (date.Date < vm.MinDate || date.Date > vm.MaxDate)
            {
                vm.Message = $"Randevu için {vm.MinDate:dd.MM.yyyy} - {vm.MaxDate:dd.MM.yyyy} arasında bir tarih seçiniz.";
            }
            else
            {
                var vet = vm.Veterinarians.First(v => v.Id == q.VeterinarianId);
                vm.Slots = await _booking.GetFreeSlotsAsync(vet, vm.SelectedService, q.PetId.Value, date.Date);
                if (vm.Slots.Count == 0)
                    vm.Message = "Bu hekimin seçilen günde uygun saati yok. Başka bir gün deneyin.";
            }
        }

        return View(vm);
    }

    // RANDEVU KAYDET: bir saate tıklanınca buraya gelir
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Create(BookingConfirmInput input)
    {
        // Tarayıcıdan gelen hiçbir şeye güvenilmez: tüm doğrulama ve kayıt BookingService'te yapılır
        var result = await _booking.BookAsync(
            CurrentUserId, input.PetId, input.ServiceId, input.VeterinarianId, input.Start);

        if (result.Status == BookingStatus.NotFound) return NotFound();

        if (result.Status == BookingStatus.SlotUnavailable)
        {
            TempData["Error"] = "Seçtiğiniz saat artık uygun değil. Lütfen başka bir saat seçin.";
            return RedirectToAction(nameof(Create), new
            {
                petId = input.PetId, clinicId = result.ClinicId, serviceId = input.ServiceId,
                veterinarianId = input.VeterinarianId, date = input.Start.Date.ToString("yyyy-MM-dd")
            });
        }

        TempData["Success"] = "Randevu talebiniz alındı. Hekim onayladığında durumu 'Onaylandı' olacaktır.";
        return RedirectToAction(nameof(Index));
    }

    // GÜNCELLEME (1/2): saat değiştirme sayfası. Gün seçilince o günün boş saatleri listelenir.
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Edit(int id, DateTime? date)
    {
        var appointment = await VisibleAppointments()
            .Include(a => a.Pet).Include(a => a.Service)
            .Include(a => a.Veterinarian).ThenInclude(v => v!.Availabilities)
            .AsNoTracking().AsSplitQuery()
            .FirstOrDefaultAsync(a => a.Id == id);
        if (appointment == null) return NotFound();

        if (!AppointmentDisplay.IsActive(appointment.Status) || appointment.StartTime <= DateTime.Now)
        {
            TempData["Error"] = "Yalnızca henüz yapılmamış, iptal/red edilmemiş randevunun saati değiştirilebilir.";
            return RedirectToAction(nameof(Index));
        }

        var vm = new AppointmentEditViewModel
        {
            Appointment = appointment,
            Date = date,
            MinDate = DateTime.Today,
            MaxDate = DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead)
        };

        if (date is { } day)
        {
            if (day.Date < vm.MinDate || day.Date > vm.MaxDate)
            {
                vm.Message = $"Randevu için {vm.MinDate:dd.MM.yyyy} - {vm.MaxDate:dd.MM.yyyy} arasında bir tarih seçiniz.";
            }
            else
            {
                vm.Slots = await _booking.GetFreeSlotsAsync(
                    appointment.Veterinarian!, appointment.DurationMinutes, appointment.PetId, day.Date, appointment.Id);
                if (vm.Slots.Count == 0)
                    vm.Message = "Bu hekimin seçilen günde uygun saati yok. Başka bir gün deneyin.";
            }
        }
        return View(vm);
    }

    // GÜNCELLEME (2/2): seçilen yeni saati kaydeder. Tüm doğrulama BookingService'te yapılır.
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Edit(int id, DateTime start)
    {
        switch (await _booking.RescheduleAsync(CurrentUserId, id, start))
        {
            case RescheduleStatus.NotFound:
                return NotFound();
            case RescheduleStatus.NotActive:
            case RescheduleStatus.InPast:
                TempData["Error"] = "Yalnızca henüz yapılmamış, iptal/red edilmemiş randevunun saati değiştirilebilir.";
                return RedirectToAction(nameof(Index));
            case RescheduleStatus.SlotUnavailable:
                TempData["Error"] = "Seçtiğiniz saat artık uygun değil. Lütfen başka bir saat seçin.";
                return RedirectToAction(nameof(Edit), new { id, date = start.Date.ToString("yyyy-MM-dd") });
            default:
                TempData["Success"] = "Randevu saati değiştirildi. Hekimin yeniden onaylaması gerekir.";
                return RedirectToAction(nameof(Index));
        }
    }

    // SİLME: Admin her randevuyu; üye yalnızca kendi iptal/red edilmiş randevusunu siler
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        switch (await _booking.DeleteAsync(CurrentUserId, IsAdmin, id))
        {
            case DeleteStatus.NotFound:
                return NotFound();
            case DeleteStatus.NotDeletable:
                TempData["Error"] = "Yalnızca iptal edilmiş ya da reddedilmiş randevu silinebilir. Aktif randevuyu önce iptal edin.";
                break;
            default:
                TempData["Success"] = "Randevu silindi.";
                break;
        }
        return RedirectToAction(nameof(Index));
    }

    // İPTAL: üye yalnızca kendi, henüz yapılmamış randevusunu iptal edebilir
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Cancel(int id)
    {
        switch (await _booking.CancelAsync(CurrentUserId, id))
        {
            case CancelStatus.NotFound:
                return NotFound();
            case CancelStatus.NotActive:
                TempData["Error"] = "Bu randevu zaten sonuçlanmış, iptal edilemez.";
                break;
            case CancelStatus.InPast:
                TempData["Error"] = "Geçmiş bir randevu iptal edilemez.";
                break;
            default:
                TempData["Success"] = "Randevu iptal edildi.";
                break;
        }
        return RedirectToAction(nameof(Index));
    }
}
