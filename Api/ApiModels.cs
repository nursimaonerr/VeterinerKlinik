using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Api;

// REST API'nin dışarıya verdiği veri şekilleri (DTO).
// Entity'ler doğrudan döndürülmez: ilişkiler döngüye girer (Clinic -> Service -> Clinic ...) ve
// şifre özeti gibi dışarı çıkmaması gereken alanlar yanlışlıkla sızabilir.

public record ClinicDto(int Id, string Name, string Address, string? Phone,
    TimeOnly OpenTime, TimeOnly CloseTime, int ServiceCount, int VeterinarianCount);

public record ServiceDto(int Id, int ClinicId, string ClinicName, string Name, string? Description,
    int DurationMinutes, decimal Price);

public record AvailabilityDto(DayOfWeek Day, TimeOnly StartTime, TimeOnly EndTime);

public record VeterinarianDto(int Id, string FullName, string? Specialties, int ClinicId, string ClinicName,
    List<string> Services, List<AvailabilityDto> Availability);

public record SlotsDto(int VeterinarianId, int ServiceId, DateTime Date, int DurationMinutes, decimal Price,
    List<DateTime> Slots);

// "O gün, bu hizmet için müsait hekim": hekim bilgisi + o günkü boş saatler
public record AvailableVeterinarianDto(int Id, string FullName, string? Specialties, int FreeSlotCount,
    DateTime FirstFreeSlot, List<DateTime> Slots);

public record VaccinationDto(int Id, string VaccineName, DateTime DateGiven, DateTime? NextDueDate, VaccineDueState Status)
{
    public static VaccinationDto From(Vaccination v, ISet<int> latestDoseIds) =>
        new(v.Id, v.VaccineName, v.DateGiven, v.NextDueDate, VaccineSchedule.StateOf(v, latestDoseIds));

    // Aşı karnesi: yeniden eskiye sıralı; her aşının yalnızca son dozu "güncel/gecikti" durumu taşır,
    // eski dozlar "Renewed" olur. REST API ve MCP aracı aynı metodu kullanır.
    public static List<VaccinationDto> Card(IEnumerable<Vaccination> vaccinations)
    {
        var all = vaccinations.ToList();
        var latestIds = VaccineSchedule.LatestDoses(all).Select(v => v.Id).ToHashSet();
        return all
            .OrderByDescending(v => v.DateGiven).ThenByDescending(v => v.Id)
            .Select(v => From(v, latestIds))
            .ToList();
    }
}

public record PetDto(int Id, string Name, string Species, string? Breed, DateTime BirthDate, string Age,
    double WeightKg, string? PhotoUrl, int OverdueVaccines, int DueSoonVaccines, string? OwnerName)
{
    // Aşı özeti gibi C# koduyla hesaplanan alanlar olduğu için bellekte dönüştürülür (pet.Vaccinations yüklü olmalı)
    public static PetDto From(Pet p, bool includeOwner)
    {
        var (overdue, soon) = VaccineSchedule.Summary(p.Vaccinations);
        return new PetDto(p.Id, p.Name, p.Species, p.Breed, p.BirthDate, PetAge.Describe(p.BirthDate),
            p.WeightKg, p.PhotoPath, overdue, soon, includeOwner ? p.Owner?.FullName : null);
    }
}

public record AppointmentDto(int Id, DateTime StartTime, DateTime EndTime, int DurationMinutes, decimal Price,
    AppointmentStatus Status, string? StatusReason, string? ExaminationNote,
    int PetId, string PetName, int ServiceId, string ServiceName,
    int VeterinarianId, string VeterinarianName, string ClinicName);

public record UserDto(string Id, string Email, string FullName, List<string> Roles);

// Veritabanı sorgusuna doğrudan çevrilen dönüşümler: .Select(Projections.AsClinic) yalnızca gereken
// sütunları çeker (entity'nin tamamını yükleyip sonra dönüştürmekten daha verimli).
public static class Projections
{
    public static readonly Expression<Func<Clinic, ClinicDto>> AsClinic = c =>
        new ClinicDto(c.Id, c.Name, c.Address, c.Phone, c.OpenTime, c.CloseTime, c.Services.Count, c.Veterinarians.Count);

    public static readonly Expression<Func<Service, ServiceDto>> AsService = s =>
        new ServiceDto(s.Id, s.ClinicId, s.Clinic!.Name, s.Name, s.Description, s.DurationMinutes, s.Price);

    public static readonly Expression<Func<Veterinarian, VeterinarianDto>> AsVeterinarian = v =>
        new VeterinarianDto(v.Id, v.FullName, v.Specialties, v.ClinicId, v.Clinic!.Name,
            v.VeterinarianServices.Select(vs => vs.Service!.Name).OrderBy(n => n).ToList(),
            v.Availabilities.OrderBy(a => a.DayOfWeek).ThenBy(a => a.StartTime)
                .Select(a => new AvailabilityDto(a.DayOfWeek, a.StartTime, a.EndTime)).ToList());

    public static readonly Expression<Func<Appointment, AppointmentDto>> AsAppointment = a =>
        new AppointmentDto(a.Id, a.StartTime, a.EndTime, a.DurationMinutes, a.Price, a.Status,
            a.StatusReason, a.ExaminationNote, a.PetId, a.Pet!.Name, a.ServiceId, a.Service!.Name,
            a.VeterinarianId, a.Veterinarian!.FullName, a.Veterinarian.Clinic!.Name);
}

// --- Gelen isteklerin şekli ve doğrulama kuralları ---
// [ApiController] bu kuralları otomatik uygular: geçersiz istek 400 (ValidationProblemDetails) ile reddedilir.

public class LoginRequest
{
    [Required(ErrorMessage = "E-posta zorunludur."), EmailAddress(ErrorMessage = "Geçerli bir e-posta giriniz.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur.")]
    public string Password { get; set; } = string.Empty;
}

public class ClinicRequest : IValidatableObject
{
    [Required(ErrorMessage = "Klinik adı zorunludur."), StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Adres zorunludur."), StringLength(250)]
    public string Address { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Geçerli bir telefon giriniz."), StringLength(20)]
    public string? Phone { get; set; }
    public TimeOnly OpenTime { get; set; } = new(9, 0);
    public TimeOnly CloseTime { get; set; } = new(18, 0);

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (CloseTime <= OpenTime)
            yield return new ValidationResult("Kapanış saati açılış saatinden sonra olmalıdır.", new[] { nameof(CloseTime) });
    }
}

public class ServiceRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir klinik numarası giriniz.")]
    public int ClinicId { get; set; }

    [Required(ErrorMessage = "Hizmet adı zorunludur."), StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)] public string? Description { get; set; }

    [Range(5, 480, ErrorMessage = "Süre 5 ile 480 dakika arasında olmalıdır.")]
    public int DurationMinutes { get; set; } = 30;

    [Range(0, 100000, ErrorMessage = "Ücret 0 ile 100000 arasında olmalıdır.")]
    public decimal Price { get; set; }
}

// PUT /api/appointments/{id}: yalnızca saat değişir (hizmet, hekim ve hayvan aynı kalır)
public class RescheduleRequest
{
    [Required(ErrorMessage = "Yeni başlangıç saati zorunludur (ör. 2026-12-28T10:00:00).")]
    public DateTime? Start { get; set; }
}

public class BookingRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir hayvan numarası giriniz.")]
    public int PetId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir hizmet numarası giriniz.")]
    public int ServiceId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir hekim numarası giriniz.")]
    public int VeterinarianId { get; set; }

    [Required(ErrorMessage = "Başlangıç saati zorunludur (ör. 2026-12-28T10:00:00).")]
    public DateTime? Start { get; set; }
}
