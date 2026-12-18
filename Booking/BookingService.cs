using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Api;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Booking;

public enum BookingStatus { Booked, NotFound, SlotUnavailable }
public enum CancelStatus { Cancelled, NotFound, NotActive, InPast }
public enum RescheduleStatus { Rescheduled, NotFound, NotActive, InPast, SlotUnavailable }
public enum DeleteStatus { Deleted, NotFound, NotDeletable }

// ClinicId: "saat dolu" durumunda MVC sayfasının kullanıcıyı aynı seçimlere geri götürebilmesi için
public record BookingResult(BookingStatus Status, Appointment? Appointment = null, int? ClinicId = null);

// Randevu kuralları: boş saat hesabı, randevu kaydı ve iptal.
// Hem web sayfaları (AppointmentsController) hem REST API aynı kuralları kullansın diye tek yerde durur.
public class BookingService
{
    // Aynı anda iki istek aynı saati almasın diye "boş mu?" kontrolü ile kayıt işlemi tek seferde
    // bir istek tarafından yapılır. (Uygulama tek sunucuda çalıştığı için bu yeterlidir.)
    private static readonly SemaphoreSlim BookingLock = new(1, 1);

    private readonly ApplicationDbContext _db;

    public BookingService(ApplicationDbContext db) => _db = db;

    // Dolu saatler = hekimin o günkü randevuları + (verildiyse) hayvanın o günkü randevuları
    // (aynı hayvan aynı anda iki hekimde olamaz). Yalnızca iptal/red edilenler saati serbest bırakır;
    // saatinden önce "Tamamlandı" yapılan bir randevu da o saati dolu tutmaya devam eder.
    // vet.Availabilities yüklenmiş olmalıdır.
    public Task<List<DateTime>> GetFreeSlotsAsync(Veterinarian vet, Service service, int? petId, DateTime date) =>
        GetFreeSlotsAsync(vet, service.DurationMinutes, petId, date, ignoreAppointmentId: null);

    // ignoreAppointmentId: saati değiştirilen randevu kendi saatini "dolu" göstermesin diye hesaba katılmaz.
    public async Task<List<DateTime>> GetFreeSlotsAsync(
        Veterinarian vet, int durationMinutes, int? petId, DateTime date, int? ignoreAppointmentId)
    {
        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);

        var busy = await _db.Appointments.AsNoTracking()
            .Where(a => (a.VeterinarianId == vet.Id || a.PetId == petId)
                        && a.Status != AppointmentStatus.Iptal && a.Status != AppointmentStatus.Reddedildi
                        && (ignoreAppointmentId == null || a.Id != ignoreAppointmentId)
                        && a.StartTime < dayEnd && a.EndTime > dayStart)
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync();

        return AvailabilityCalculator.FreeSlots(
            dayStart, vet.Availabilities, busy.Select(b => (b.StartTime, b.EndTime)),
            durationMinutes, DateTime.Now);
    }

    // Randevu aranabilecek tarih aralığı: bugünden itibaren en fazla MaxDaysAhead gün. Uygunsa null döner.
    // REST API ve MCP aynı kuralı ve aynı mesajı kullanır.
    public static string? DateRangeError(DateTime day)
    {
        var min = DateTime.Today;
        var max = DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead);
        return day.Date < min || day.Date > max
            ? $"Tarih {min:yyyy-MM-dd} ile {max:yyyy-MM-dd} arasında olmalıdır."
            : null;
    }

    // Belirli bir günde, bir hizmet için uygun hekimler: hizmeti veren, o gün çalışan VE o gün en az
    // bir boş saati kalan hekimler; her biriyle birlikte boş saatleri.
    public async Task<List<AvailableVeterinarianDto>> GetAvailableVeterinariansAsync(Service service, DateTime day, int? petId)
    {
        // Önce veritabanında daralt: aynı klinik, hizmeti veren, o haftanın gününde çalışma aralığı olan hekimler
        var dayOfWeek = day.DayOfWeek;
        var candidates = await _db.Veterinarians.AsNoTracking()
            .Include(v => v.Availabilities)
            .Where(v => v.ClinicId == service.ClinicId
                        && v.VeterinarianServices.Any(vs => vs.ServiceId == service.Id)
                        && v.Availabilities.Any(a => a.DayOfWeek == dayOfWeek))
            .OrderBy(v => v.FullName)
            .ToListAsync();

        // Sonra her adayın o günkü boş saatlerini hesapla; hiç boş saati kalmayan hekim listeye girmez
        var result = new List<AvailableVeterinarianDto>();
        foreach (var vet in candidates)
        {
            var slots = await GetFreeSlotsAsync(vet, service, petId, day.Date);
            if (slots.Count > 0)
                result.Add(new AvailableVeterinarianDto(vet.Id, vet.FullName, vet.Specialties, slots.Count, slots[0], slots));
        }
        return result;
    }

    public async Task<BookingResult> BookAsync(string ownerId, int petId, int serviceId, int veterinarianId, DateTime start)
    {
        await BookingLock.WaitAsync();
        try
        {
            // İstemciden gelen hiçbir şeye güvenilmez: her kayıt veritabanından yeniden doğrulanır
            var pet = await _db.Pets.FirstOrDefaultAsync(p => p.Id == petId && p.OwnerId == ownerId);
            var service = await _db.Services.FindAsync(serviceId);
            var vet = await _db.Veterinarians
                .Include(v => v.Availabilities)
                .Include(v => v.VeterinarianServices)
                .FirstOrDefaultAsync(v => v.Id == veterinarianId);

            if (pet == null || service == null || vet == null
                || vet.ClinicId != service.ClinicId
                || !vet.VeterinarianServices.Any(vs => vs.ServiceId == service.Id))
                return new BookingResult(BookingStatus.NotFound);

            // Seçilen saat, hesaplanan boş saatlerden biri olmalı: çalışma saati içinde mi, geçmişte mi,
            // hekim ya da hayvan o saatte dolu mu? Hepsi bu tek kontrolde bakılır.
            var date = start.Date;
            var inWindow = date >= DateTime.Today && date <= DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead);
            var free = inWindow ? await GetFreeSlotsAsync(vet, service, pet.Id, date) : new List<DateTime>();

            if (!free.Contains(start))
                return new BookingResult(BookingStatus.SlotUnavailable, ClinicId: service.ClinicId);

            var appointment = new Appointment
            {
                PetId = pet.Id,
                ServiceId = service.Id,
                VeterinarianId = vet.Id,
                StartTime = start,
                EndTime = start.AddMinutes(service.DurationMinutes),
                // Randevu anındaki süre ve ücret saklanır: hizmet sonradan değişse de bu kayıt bozulmaz
                DurationMinutes = service.DurationMinutes,
                Price = service.Price,
                Status = AppointmentStatus.Bekliyor
            };
            _db.Appointments.Add(appointment);
            await _db.SaveChangesAsync();
            return new BookingResult(BookingStatus.Booked, appointment, service.ClinicId);
        }
        finally
        {
            BookingLock.Release();
        }
    }

    // Üye yalnızca kendi, henüz yapılmamış ve sonuçlanmamış randevusunu iptal edebilir
    public async Task<CancelStatus> CancelAsync(string ownerId, int appointmentId)
    {
        var appointment = await _db.Appointments.Include(a => a.Pet)
            .FirstOrDefaultAsync(a => a.Id == appointmentId && a.Pet!.OwnerId == ownerId);
        if (appointment == null) return CancelStatus.NotFound;

        if (!AppointmentDisplay.IsActive(appointment.Status)) return CancelStatus.NotActive;
        if (appointment.StartTime <= DateTime.Now) return CancelStatus.InPast;

        appointment.Status = AppointmentStatus.Iptal;
        appointment.StatusReason = "Üye tarafından iptal edildi.";
        await _db.SaveChangesAsync();
        return CancelStatus.Cancelled;
    }

    // GÜNCELLEME: üye kendi, henüz yapılmamış randevusunun saatini değiştirir (hizmet, hekim ve hayvan aynı kalır).
    // Yeni saat de yeni randevu gibi denetlenir (çalışma saati, hekim/hayvan doluluğu, 30 gün sınırı).
    // Saat değiştiği için hekimin onayı yeniden gerekir: durum "Bekliyor"a döner.
    public async Task<RescheduleStatus> RescheduleAsync(string ownerId, int appointmentId, DateTime newStart)
    {
        await BookingLock.WaitAsync();
        try
        {
            var appointment = await _db.Appointments.Include(a => a.Pet)
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.Pet!.OwnerId == ownerId);
            if (appointment == null) return RescheduleStatus.NotFound;

            if (!AppointmentDisplay.IsActive(appointment.Status)) return RescheduleStatus.NotActive;
            if (appointment.StartTime <= DateTime.Now) return RescheduleStatus.InPast;

            var vet = await _db.Veterinarians.Include(v => v.Availabilities)
                .FirstOrDefaultAsync(v => v.Id == appointment.VeterinarianId);
            if (vet == null) return RescheduleStatus.NotFound;

            var date = newStart.Date;
            var inWindow = date >= DateTime.Today && date <= DateTime.Today.AddDays(AvailabilityCalculator.MaxDaysAhead);
            var free = inWindow
                ? await GetFreeSlotsAsync(vet, appointment.DurationMinutes, appointment.PetId, date, appointment.Id)
                : new List<DateTime>();
            if (!free.Contains(newStart)) return RescheduleStatus.SlotUnavailable;

            if (newStart != appointment.StartTime)
            {
                appointment.StatusReason = $"Üye saati değiştirdi (önceki: {appointment.StartTime:dd.MM.yyyy HH:mm}).";
                appointment.StartTime = newStart;
                appointment.EndTime = newStart.AddMinutes(appointment.DurationMinutes);
                appointment.Status = AppointmentStatus.Bekliyor;
                await _db.SaveChangesAsync();
            }
            return RescheduleStatus.Rescheduled;
        }
        finally
        {
            BookingLock.Release();
        }
    }

    // SİLME: Admin her randevuyu silebilir. Üye yalnızca kendi iptal/red edilmiş randevularını siler
    // (aktif randevu önce iptal edilir; tamamlanmış randevu muayene geçmişi olduğu için üye tarafından silinemez).
    public async Task<DeleteStatus> DeleteAsync(string userId, bool isAdmin, int appointmentId)
    {
        var appointment = await _db.Appointments.Include(a => a.Pet)
            .FirstOrDefaultAsync(a => a.Id == appointmentId && (isAdmin || a.Pet!.OwnerId == userId));
        if (appointment == null) return DeleteStatus.NotFound;

        var removable = appointment.Status is AppointmentStatus.Iptal or AppointmentStatus.Reddedildi;
        if (!isAdmin && !removable) return DeleteStatus.NotDeletable;

        _db.Appointments.Remove(appointment);
        await _db.SaveChangesAsync();
        return DeleteStatus.Deleted;
    }
}
