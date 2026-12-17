using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers.Api;

public record StatusCount(AppointmentStatus Status, int Count);
public record ServiceStat(int ServiceId, string ServiceName, int Appointments, decimal Revenue);
public record VetWorkload(int VeterinarianId, string FullName, int Total, int Pending, int Approved, int Completed, int ClosedWithoutExam);
public record MonthlyRevenue(int Year, int Month, int CompletedAppointments, decimal Revenue);
public record VaccineAlert(int PetId, string PetName, string? OwnerName, string? OwnerEmail,
    string VaccineName, DateTime NextDueDate, int DaysLeft, VaccineDueState Status);

// Yönetici raporları. Her uç nokta farklı bir LINQ işlemini gösterir:
// GroupBy, Count, Sum, GroupJoin, OrderBy/ThenBy, Take, Where, SelectMany.
//
// Not: SQLite, decimal (para) sütunlarında toplama/sıralamayı veritabanında yapamaz. Bu yüzden para
// içeren raporlarda gereken sütunlar önce çekilir, gruplama ve toplama bellekte LINQ ile yapılır
// (LINQ to Objects). Yalnızca sayma yapan raporlar ise doğrudan SQL'e çevrilir.
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/reports")]
public class ReportsApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public ReportsApiController(ApplicationDbContext db) => _db = db;

    // Durum başına randevu sayısı. GroupBy + Count veritabanında (SQL GROUP BY) çalışır.
    [HttpGet("appointments-by-status")]
    public async Task<ActionResult<List<StatusCount>>> ByStatus()
    {
        var counts = await _db.Appointments.AsNoTracking()
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        // Hiç randevusu olmayan durumlar da 0 olarak listelensin
        return Enum.GetValues<AppointmentStatus>()
            .Select(s => new StatusCount(s, counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0))
            .ToList();
    }

    // En çok randevu alan hizmetler ve (tamamlanan muayenelerden) elde edilen gelir
    [HttpGet("top-services")]
    public async Task<ActionResult<List<ServiceStat>>> TopServices([Range(1, 50, ErrorMessage = "top 1 ile 50 arasında olmalıdır.")] int top = 5)
    {
        var rows = await _db.Appointments.AsNoTracking()
            .Where(a => a.Status != AppointmentStatus.Iptal && a.Status != AppointmentStatus.Reddedildi)
            .Select(a => new { a.ServiceId, ServiceName = a.Service!.Name, a.Status, a.Price })
            .ToListAsync();

        return rows
            .GroupBy(r => new { r.ServiceId, r.ServiceName })
            .Select(g => new ServiceStat(
                g.Key.ServiceId, g.Key.ServiceName, g.Count(),
                g.Where(r => r.Status == AppointmentStatus.Tamamlandi).Sum(r => r.Price)))
            .OrderByDescending(s => s.Appointments).ThenByDescending(s => s.Revenue)
            .Take(top)
            .ToList();
    }

    // Hekim başına iş yükü. Hiç randevusu olmayan hekim de 0 ile listelenir: bunu GroupJoin (sol birleştirme) sağlar.
    [HttpGet("vet-workload")]
    public async Task<ActionResult<List<VetWorkload>>> VetWorkloads()
    {
        var vets = await _db.Veterinarians.AsNoTracking().Select(v => new { v.Id, v.FullName }).ToListAsync();
        var appointments = await _db.Appointments.AsNoTracking().Select(a => new { a.VeterinarianId, a.Status }).ToListAsync();

        return vets
            .GroupJoin(appointments, v => v.Id, a => a.VeterinarianId, (v, list) =>
            {
                var statuses = list.Select(a => a.Status).ToList();
                return new VetWorkload(
                    v.Id, v.FullName, statuses.Count,
                    statuses.Count(s => s == AppointmentStatus.Bekliyor),
                    statuses.Count(s => s == AppointmentStatus.Onaylandi),
                    statuses.Count(s => s == AppointmentStatus.Tamamlandi),
                    statuses.Count(s => s is AppointmentStatus.Reddedildi or AppointmentStatus.Iptal));
            })
            .OrderByDescending(w => w.Total).ThenBy(w => w.FullName)
            .ToList();
    }

    // Aylık gelir: yalnızca tamamlanan muayeneler sayılır
    [HttpGet("monthly-revenue")]
    public async Task<ActionResult<List<MonthlyRevenue>>> MonthlyRevenues(int? year)
    {
        var rows = await _db.Appointments.AsNoTracking()
            .Where(a => a.Status == AppointmentStatus.Tamamlandi)
            .Select(a => new { a.StartTime, a.Price })
            .ToListAsync();

        return rows
            .Where(r => !year.HasValue || r.StartTime.Year == year.Value)
            .GroupBy(r => new { r.StartTime.Year, r.StartTime.Month })
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new MonthlyRevenue(g.Key.Year, g.Key.Month, g.Count(), g.Sum(r => r.Price)))
            .ToList();
    }

    // Aşısı gecikmiş ya da 30 gün içinde dolacak hastalar (hatırlatma listesi).
    // Her aşının yalnızca son dozuna bakılır; SelectMany her hayvanın dozlarını tek listeye açar.
    [HttpGet("vaccine-alerts")]
    public async Task<ActionResult<List<VaccineAlert>>> VaccineAlerts()
    {
        var vaccinations = await _db.Vaccinations.AsNoTracking()
            .Include(v => v.Pet).ThenInclude(p => p!.Owner)
            .ToListAsync();

        return vaccinations
            .GroupBy(v => v.PetId)
            .SelectMany(g =>
            {
                var latest = VaccineSchedule.LatestDoses(g);
                var ids = latest.Select(v => v.Id).ToHashSet();
                return latest.Select(v => new { Vaccination = v, State = VaccineSchedule.StateOf(v, ids) });
            })
            .Where(x => x.State is VaccineDueState.Overdue or VaccineDueState.DueSoon)
            .OrderBy(x => x.Vaccination.NextDueDate)
            .Select(x => new VaccineAlert(
                x.Vaccination.PetId, x.Vaccination.Pet!.Name,
                x.Vaccination.Pet.Owner?.FullName, x.Vaccination.Pet.Owner?.Email,
                x.Vaccination.VaccineName, x.Vaccination.NextDueDate!.Value,
                (x.Vaccination.NextDueDate.Value.Date - DateTime.Today).Days, x.State))
            .ToList();
    }
}
