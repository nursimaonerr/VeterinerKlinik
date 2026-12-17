using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Api;
using VeterinerKlinik.Booking;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;

namespace VeterinerKlinik.Controllers.Api;

// Hekimler: salt okunur ve herkese açık.
//   GET /api/veterinarians?clinicId=1&serviceId=2                    liste (isteğe bağlı filtreler)
//   GET /api/veterinarians/{id}                                      tek hekim
//   GET /api/veterinarians/available?serviceId=2&date=2026-12-21     o gün bu hizmet için müsait hekimler
//   GET /api/veterinarians/{id}/slots?serviceId=2&date=2026-12-21    tek hekimin o günkü boş saatleri
// Son ikisinde isteğe bağlı &petId=1 verilirse (yalnızca hayvanın sahibi) hayvanın kendi başka randevuları da
// hesaba katılır: aynı hayvan aynı anda iki yerde olamaz.
[ApiController]
[Route("api/veterinarians")]
public class VeterinariansApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly BookingService _booking;

    public VeterinariansApiController(ApplicationDbContext db, BookingService booking)
    {
        _db = db;
        _booking = booking;
    }

    [HttpGet]
    public async Task<ActionResult<List<VeterinarianDto>>> GetAll(int? clinicId, int? serviceId)
    {
        var query = _db.Veterinarians.AsNoTracking().AsQueryable();
        if (clinicId.HasValue) query = query.Where(v => v.ClinicId == clinicId.Value);
        if (serviceId.HasValue) query = query.Where(v => v.VeterinarianServices.Any(vs => vs.ServiceId == serviceId.Value));

        return await query.OrderBy(v => v.FullName).Select(Projections.AsVeterinarian).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<VeterinarianDto>> GetById(int id)
    {
        var dto = await _db.Veterinarians.AsNoTracking()
            .Where(v => v.Id == id).Select(Projections.AsVeterinarian).FirstOrDefaultAsync();
        return dto == null ? NotFound() : dto;
    }

    // Belirli bir tarihte, seçilen hizmet için uygun hekimler: hizmeti veren, o gün çalışan VE o gün
    // en az bir boş saati kalan hekimler. Her hekimle birlikte boş saatleri de gelir.
    [HttpGet("available")]
    public async Task<ActionResult<List<AvailableVeterinarianDto>>> GetAvailable(int serviceId, DateTime? date, int? petId)
    {
        if (CheckDate(date) is { } dateError) return dateError;
        var day = date!.Value.Date;

        var service = await _db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId);
        if (service == null) return NotFound();

        if (petId.HasValue && !await OwnsPetAsync(petId.Value)) return NotFound();

        // Önce veritabanında daralt: aynı klinik, hizmeti veren, o haftanın gününde çalışma aralığı olan hekimler
        var dayOfWeek = day.DayOfWeek;
        var candidates = await _db.Veterinarians.AsNoTracking()
            .Include(v => v.Availabilities)
            .Where(v => v.ClinicId == service.ClinicId
                        && v.VeterinarianServices.Any(vs => vs.ServiceId == serviceId)
                        && v.Availabilities.Any(a => a.DayOfWeek == dayOfWeek))
            .OrderBy(v => v.FullName)
            .ToListAsync();

        // Sonra her adayın o günkü boş saatlerini hesapla; hiç boş saati kalmayan hekim listeye girmez
        var result = new List<AvailableVeterinarianDto>();
        foreach (var vet in candidates)
        {
            var slots = await _booking.GetFreeSlotsAsync(vet, service, petId, day);
            if (slots.Count > 0)
                result.Add(new AvailableVeterinarianDto(vet.Id, vet.FullName, vet.Specialties, slots.Count, slots[0], slots));
        }
        return result;
    }

    [HttpGet("{id:int}/slots")]
    public async Task<ActionResult<SlotsDto>> GetSlots(int id, int serviceId, DateTime? date, int? petId)
    {
        if (CheckDate(date) is { } dateError) return dateError;
        var day = date!.Value.Date;

        var vet = await _db.Veterinarians.AsNoTracking()
            .Include(v => v.Availabilities)
            .Include(v => v.VeterinarianServices)
            .FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null) return NotFound();

        var service = await _db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId);
        if (service == null || service.ClinicId != vet.ClinicId || !vet.VeterinarianServices.Any(vs => vs.ServiceId == serviceId))
            return ValidationProblem(Error("serviceId", "Bu hekim seçilen hizmeti vermiyor."));

        if (petId.HasValue && !await OwnsPetAsync(petId.Value)) return NotFound();

        var slots = await _booking.GetFreeSlotsAsync(vet, service, petId, day);
        return new SlotsDto(vet.Id, service.Id, day, service.DurationMinutes, service.Price, slots);
    }

    // --- Yardımcı metotlar ---

    // Tarih zorunlu ve bugünden itibaren en fazla 30 gün içinde olmalı; hata varsa 400 yanıtı döner
    private ActionResult? CheckDate(DateTime? date)
    {
        if (date is not { } day)
            return ValidationProblem(Error("date", "Tarih zorunludur (ör. 2026-12-21)."));

        var min = DateTime.Today;
        var max = DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead);
        if (day.Date < min || day.Date > max)
            return ValidationProblem(Error("date", $"Tarih {min:yyyy-MM-dd} ile {max:yyyy-MM-dd} arasında olmalıdır."));

        return null;
    }

    // Başkasının hayvanının randevu bilgisini sezdirmemek için petId yalnızca sahibi tarafından kullanılabilir
    private async Task<bool> OwnsPetAsync(int petId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return userId != null && await _db.Pets.AnyAsync(p => p.Id == petId && p.OwnerId == userId);
    }

    private static ValidationProblemDetails Error(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = new[] { message } });
}
