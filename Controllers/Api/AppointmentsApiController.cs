using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Api;
using VeterinerKlinik.Booking;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers.Api;

// Randevular. Kim ne görür: Üye kendi hayvanlarının, Veteriner kendisine alınan, Admin hepsini.
//   GET  /api/appointments[?status=Bekliyor&from=2026-12-01&to=2026-12-31]
//   GET  /api/appointments/{id}
//   POST /api/appointments              randevu al (yalnızca Üye)
//   PUT  /api/appointments/{id}         saat değiştir (yalnızca Üye)
//   POST /api/appointments/{id}/cancel  iptal et   (yalnızca Üye)
//   DELETE /api/appointments/{id}       sil        (Admin: hepsini, Üye: kendi iptal/red edilmişlerini)
[ApiController]
[Authorize]
[Route("api/appointments")]
public class AppointmentsApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly BookingService _booking;

    public AppointmentsApiController(ApplicationDbContext db, BookingService booking)
    {
        _db = db;
        _booking = booking;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    // Yetki kuralı tek yerde: rolüne göre kullanıcının göreceği randevular
    private IQueryable<Appointment> VisibleAppointments()
    {
        if (User.IsInRole(Roles.Admin)) return _db.Appointments;
        if (User.IsInRole(Roles.Veteriner)) return _db.Appointments.Where(a => a.Veterinarian!.UserId == CurrentUserId);
        return _db.Appointments.Where(a => a.Pet!.OwnerId == CurrentUserId);
    }

    [HttpGet]
    public async Task<ActionResult<List<AppointmentDto>>> GetAll(AppointmentStatus? status, DateTime? from, DateTime? to)
    {
        var query = VisibleAppointments().AsNoTracking();
        if (status.HasValue) query = query.Where(a => a.Status == status.Value);
        if (from.HasValue) query = query.Where(a => a.StartTime >= from.Value.Date);
        if (to.HasValue) query = query.Where(a => a.StartTime < to.Value.Date.AddDays(1)); // bitiş günü dahil

        return await query.OrderBy(a => a.StartTime).Select(Projections.AsAppointment).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AppointmentDto>> GetById(int id)
    {
        var dto = await FindDtoAsync(id);
        return dto == null ? NotFound() : dto;
    }

    [HttpPost, Authorize(Roles = Roles.Uye), Consumes("application/json")]
    public async Task<ActionResult<AppointmentDto>> Create(BookingRequest request)
    {
        var result = await _booking.BookAsync(
            CurrentUserId, request.PetId, request.ServiceId, request.VeterinarianId, request.Start!.Value);

        switch (result.Status)
        {
            case BookingStatus.NotFound:
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "Kayıt bulunamadı",
                    detail: "Hayvan size ait değil ya da hekim bu hizmeti vermiyor.");
            case BookingStatus.SlotUnavailable:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Saat uygun değil",
                    detail: "Seçilen saat dolu, geçmişte, çalışma saati dışında ya da 30 günden uzakta.");
            default:
                return CreatedAtAction(nameof(GetById), new { id = result.Appointment!.Id },
                    await FindDtoAsync(result.Appointment.Id));
        }
    }

    // GÜNCELLEME: üye kendi aktif randevusunun saatini değiştirir; hekim onayı yeniden gerekir (durum Bekliyor olur)
    [HttpPut("{id:int}"), Authorize(Roles = Roles.Uye), Consumes("application/json")]
    public async Task<ActionResult<AppointmentDto>> Reschedule(int id, RescheduleRequest request)
    {
        switch (await _booking.RescheduleAsync(CurrentUserId, id, request.Start!.Value))
        {
            case RescheduleStatus.NotFound:
                return NotFound();
            case RescheduleStatus.NotActive:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Değiştirilemez",
                    detail: "Bu randevu zaten sonuçlanmış (iptal, red ya da tamamlanmış).");
            case RescheduleStatus.InPast:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Değiştirilemez",
                    detail: "Geçmiş bir randevunun saati değiştirilemez.");
            case RescheduleStatus.SlotUnavailable:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Saat uygun değil",
                    detail: "Seçilen saat dolu, geçmişte, çalışma saati dışında ya da 30 günden uzakta.");
            default:
                var dto = await FindDtoAsync(id);
                return dto == null ? NotFound() : dto;
        }
    }

    // SİLME: Admin her randevuyu, üye yalnızca kendi iptal/red edilmiş randevusunu siler
    [HttpDelete("{id:int}"), Authorize(Roles = Roles.Admin + "," + Roles.Uye)]
    public async Task<IActionResult> Delete(int id)
    {
        switch (await _booking.DeleteAsync(CurrentUserId, User.IsInRole(Roles.Admin), id))
        {
            case DeleteStatus.NotFound:
                return NotFound();
            case DeleteStatus.NotDeletable:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Silinemez",
                    detail: "Yalnızca iptal edilmiş ya da reddedilmiş randevu silinebilir. Aktif randevuyu önce iptal edin.");
            default:
                return NoContent();
        }
    }

    [HttpPost("{id:int}/cancel"), Authorize(Roles = Roles.Uye)]
    public async Task<ActionResult<AppointmentDto>> Cancel(int id)
    {
        switch (await _booking.CancelAsync(CurrentUserId, id))
        {
            case CancelStatus.NotFound:
                return NotFound();
            case CancelStatus.NotActive:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "İptal edilemez",
                    detail: "Bu randevu zaten sonuçlanmış.");
            case CancelStatus.InPast:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "İptal edilemez",
                    detail: "Geçmiş bir randevu iptal edilemez.");
            default:
                var dto = await FindDtoAsync(id);
                return dto == null ? NotFound() : dto;
        }
    }

    private Task<AppointmentDto?> FindDtoAsync(int id) =>
        VisibleAppointments().AsNoTracking().Where(a => a.Id == id).Select(Projections.AsAppointment).FirstOrDefaultAsync();
}
