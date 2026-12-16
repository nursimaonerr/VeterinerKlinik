using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Controllers;

// Randevu alma, listeleme ve iptal.
// Üye yalnızca kendi hayvanlarının randevularını görür; Admin tüm randevuları okuyabilir.
[Authorize(Roles = Roles.Admin + "," + Roles.Uye)]
public class AppointmentsController : Controller
{
    // Aynı anda iki üye aynı saati almasın diye "boş mu?" kontrolü ile kayıt işlemi tek seferde
    // bir istek tarafından yapılır. (Uygulama tek sunucuda çalıştığı için bu yeterlidir.)
    private static readonly SemaphoreSlim BookingLock = new(1, 1);

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public AppointmentsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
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
                vm.Slots = await GetFreeSlotsAsync(vet, vm.SelectedService, q.PetId.Value, date.Date);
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
        await BookingLock.WaitAsync();
        try
        {
            // Tarayıcıdan gelen hiçbir şeye güvenilmez: her kayıt veritabanından yeniden doğrulanır
            var pet = await _db.Pets.FirstOrDefaultAsync(p => p.Id == input.PetId && p.OwnerId == CurrentUserId);
            var service = await _db.Services.FindAsync(input.ServiceId);
            var vet = await _db.Veterinarians
                .Include(v => v.Availabilities)
                .Include(v => v.VeterinarianServices)
                .FirstOrDefaultAsync(v => v.Id == input.VeterinarianId);

            if (pet == null || service == null || vet == null
                || vet.ClinicId != service.ClinicId
                || !vet.VeterinarianServices.Any(vs => vs.ServiceId == service.Id))
                return NotFound();

            // Seçilen saat, hesaplanan boş saatlerden biri olmalı: çalışma saati içinde mi, geçmişte mi,
            // hekim ya da hayvan o saatte dolu mu? Hepsi bu tek kontrolde bakılır.
            var date = input.Start.Date;
            var inWindow = date >= DateTime.Today && date <= DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead);
            var free = inWindow ? await GetFreeSlotsAsync(vet, service, pet.Id, date) : new List<DateTime>();

            if (!free.Contains(input.Start))
            {
                TempData["Error"] = "Seçtiğiniz saat artık uygun değil. Lütfen başka bir saat seçin.";
                return RedirectToAction(nameof(Create), new
                {
                    petId = pet.Id, clinicId = service.ClinicId, serviceId = service.Id,
                    veterinarianId = vet.Id, date = date.ToString("yyyy-MM-dd")
                });
            }

            _db.Appointments.Add(new Appointment
            {
                PetId = pet.Id,
                ServiceId = service.Id,
                VeterinarianId = vet.Id,
                StartTime = input.Start,
                EndTime = input.Start.AddMinutes(service.DurationMinutes),
                // Randevu anındaki süre ve ücret saklanır: hizmet sonradan değişse de bu kayıt bozulmaz
                DurationMinutes = service.DurationMinutes,
                Price = service.Price,
                Status = AppointmentStatus.Bekliyor
            });
            await _db.SaveChangesAsync();
        }
        finally
        {
            BookingLock.Release();
        }

        TempData["Success"] = "Randevu talebiniz alındı. Hekim onayladığında durumu 'Onaylandı' olacaktır.";
        return RedirectToAction(nameof(Index));
    }

    // İPTAL: üye yalnızca kendi, henüz yapılmamış randevusunu iptal edebilir
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Cancel(int id)
    {
        var appointment = await _db.Appointments.Include(a => a.Pet)
            .FirstOrDefaultAsync(a => a.Id == id && a.Pet!.OwnerId == CurrentUserId);
        if (appointment == null) return NotFound();

        if (!AppointmentDisplay.IsActive(appointment.Status))
            TempData["Error"] = "Bu randevu zaten sonuçlanmış, iptal edilemez.";
        else if (appointment.StartTime <= DateTime.Now)
            TempData["Error"] = "Geçmiş bir randevu iptal edilemez.";
        else
        {
            appointment.Status = AppointmentStatus.Iptal;
            appointment.StatusReason = "Üye tarafından iptal edildi.";
            await _db.SaveChangesAsync();
            TempData["Success"] = "Randevu iptal edildi.";
        }
        return RedirectToAction(nameof(Index));
    }

    // --- Yardımcı metot ---

    // Dolu saatler = hekimin o günkü canlı randevuları + hayvanın o günkü canlı randevuları
    // (aynı hayvan aynı anda iki hekimde olamaz). Yalnızca iptal/red edilenler saati serbest bırakır;
    // saatinden önce "Tamamlandı" yapılan bir randevu da o saati dolu tutmaya devam eder.
    private async Task<List<DateTime>> GetFreeSlotsAsync(Veterinarian vet, Service service, int petId, DateTime date)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);

        var busy = await _db.Appointments.AsNoTracking()
            .Where(a => (a.VeterinarianId == vet.Id || a.PetId == petId)
                        && a.Status != AppointmentStatus.Iptal && a.Status != AppointmentStatus.Reddedildi
                        && a.StartTime < dayEnd && a.EndTime > dayStart)
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync();

        return AvailabilityCalculator.FreeSlots(
            dayStart, vet.Availabilities, busy.Select(b => (b.StartTime, b.EndTime)),
            service.DurationMinutes, DateTime.Now);
    }
}
