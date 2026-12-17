using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Api;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers.Api;

// Hizmetler: okuma herkese açık, yazma yalnızca Admin.
//   GET /api/services?clinicId=1&q=muayene&maxPrice=600   (üç filtre de isteğe bağlı)
//   GET/POST/PUT/DELETE  /api/services/{id}
[ApiController]
[Route("api/services")]
public class ServicesApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public ServicesApiController(ApplicationDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<ServiceDto>>> GetAll(int? clinicId, string? q, decimal? maxPrice)
    {
        // LINQ sorguları parça parça kurulur: her filtre yalnızca istekte verildiyse eklenir
        var query = _db.Services.AsNoTracking().AsQueryable();
        if (clinicId.HasValue) query = query.Where(s => s.ClinicId == clinicId.Value);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(s => s.Name.Contains(q.Trim()));
        if (maxPrice.HasValue) query = query.Where(s => s.Price <= maxPrice.Value);

        return await query.OrderBy(s => s.Name).Select(Projections.AsService).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ServiceDto>> GetById(int id)
    {
        var dto = await FindDtoAsync(id);
        return dto == null ? NotFound() : dto;
    }

    [HttpPost, Authorize(Roles = Roles.Admin), Consumes("application/json")]
    public async Task<ActionResult<ServiceDto>> Create(ServiceRequest request)
    {
        if (!await _db.Clinics.AnyAsync(c => c.Id == request.ClinicId))
            return ClinicNotFound();

        var service = new Service();
        Apply(request, service);
        _db.Services.Add(service);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = service.Id }, await FindDtoAsync(service.Id));
    }

    [HttpPut("{id:int}"), Authorize(Roles = Roles.Admin), Consumes("application/json")]
    public async Task<ActionResult<ServiceDto>> Update(int id, ServiceRequest request)
    {
        var service = await _db.Services.FindAsync(id);
        if (service == null) return NotFound();
        if (!await _db.Clinics.AnyAsync(c => c.Id == request.ClinicId))
            return ClinicNotFound();

        Apply(request, service);
        await _db.SaveChangesAsync();

        var dto = await FindDtoAsync(id);
        return dto == null ? NotFound() : dto;
    }

    [HttpDelete("{id:int}"), Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var service = await _db.Services.FindAsync(id);
        if (service == null) return NotFound();

        if (await _db.Appointments.AnyAsync(a => a.ServiceId == id))
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: "Hizmet silinemez", detail: "Bu hizmete ait randevular olduğu için silinemez.");

        _db.Services.Remove(service);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private ActionResult ClinicNotFound() =>
        ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            [nameof(ServiceRequest.ClinicId)] = new[] { "Böyle bir klinik yok." }
        }));

    private Task<ServiceDto?> FindDtoAsync(int id) =>
        _db.Services.AsNoTracking().Where(s => s.Id == id).Select(Projections.AsService).FirstOrDefaultAsync();

    private static void Apply(ServiceRequest request, Service service)
    {
        service.ClinicId = request.ClinicId;
        service.Name = request.Name.Trim();
        service.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        service.DurationMinutes = request.DurationMinutes;
        service.Price = request.Price;
    }
}
