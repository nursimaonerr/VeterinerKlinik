using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Api;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers.Api;

// Klinikler: okuma herkese açık (randevu almak isteyen ziyaretçi de görebilsin), yazma yalnızca Admin.
//   GET    /api/clinics        liste
//   GET    /api/clinics/{id}   tek klinik
//   POST   /api/clinics        ekle      (Admin)
//   PUT    /api/clinics/{id}   güncelle  (Admin)
//   DELETE /api/clinics/{id}   sil       (Admin)
[ApiController]
[Route("api/clinics")]
public class ClinicsApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public ClinicsApiController(ApplicationDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<ClinicDto>>> GetAll() =>
        await _db.Clinics.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(Projections.AsClinic)
            .ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClinicDto>> GetById(int id)
    {
        var dto = await FindDtoAsync(id);
        return dto == null ? NotFound() : dto;
    }

    [HttpPost, Authorize(Roles = Roles.Admin), Consumes("application/json")]
    public async Task<ActionResult<ClinicDto>> Create(ClinicRequest request)
    {
        var clinic = new Clinic();
        Apply(request, clinic);
        _db.Clinics.Add(clinic);
        await _db.SaveChangesAsync();

        // 201 Created + yeni kaydın adresi (Location başlığı)
        return CreatedAtAction(nameof(GetById), new { id = clinic.Id }, await FindDtoAsync(clinic.Id));
    }

    [HttpPut("{id:int}"), Authorize(Roles = Roles.Admin), Consumes("application/json")]
    public async Task<ActionResult<ClinicDto>> Update(int id, ClinicRequest request)
    {
        var clinic = await _db.Clinics.FindAsync(id);
        if (clinic == null) return NotFound();

        Apply(request, clinic);
        await _db.SaveChangesAsync();

        var dto = await FindDtoAsync(id);
        return dto == null ? NotFound() : dto;
    }

    [HttpDelete("{id:int}"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var clinic = await _db.Clinics.FindAsync(id);
        if (clinic == null) return NotFound();

        // Randevusu olan kliniğin silinmesi geçmiş kayıtları bozar (web sayfasındaki kuralla aynı)
        var hasAppointments = await _db.Appointments
            .AnyAsync(a => a.Service!.ClinicId == id || a.Veterinarian!.ClinicId == id);
        if (hasAppointments)
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: "Klinik silinemez", detail: "Bu kliniğe ait randevular olduğu için silinemez.");

        _db.Clinics.Remove(clinic); // hizmetler ve hekimler cascade ile silinir
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private Task<ClinicDto?> FindDtoAsync(int id) =>
        _db.Clinics.AsNoTracking().Where(c => c.Id == id).Select(Projections.AsClinic).FirstOrDefaultAsync();

    private static void Apply(ClinicRequest request, Clinic clinic)
    {
        clinic.Name = request.Name.Trim();
        clinic.Address = request.Address.Trim();
        clinic.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        clinic.OpenTime = request.OpenTime;
        clinic.CloseTime = request.CloseTime;
    }
}
