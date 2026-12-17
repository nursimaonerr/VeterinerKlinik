using System.ComponentModel;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using VeterinerKlinik.Api;
using VeterinerKlinik.Booking;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Mcp;

// Yapay zekâ asistanının (Claude Desktop, VS Code, MCP Inspector) çağırabileceği araçlar.
// Kurallar şöyle tek yerde kalır: boş saat ve randevu kaydı BookingService'ten, aşı karnesi
// VaccinationDto.Card'dan, listeleme dönüşümleri Projections'tan gelir; bu sınıf yalnızca
// "kim çağırıyor, buna yetkisi var mı, sonucu nasıl anlatayım" kısmını yapar.
// Hata durumunda McpException fırlatılır: mesaj yapay zekâya "nedenini" açıklar (isError = true).
[McpServerToolType]
public class VeterinerTools
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly ApplicationDbContext _db;
    private readonly BookingService _booking;
    private readonly ClaimsPrincipal _user;

    public VeterinerTools(ApplicationDbContext db, BookingService booking, IHttpContextAccessor http)
    {
        _db = db;
        _booking = booking;
        // /mcp ucu Basic kimlik doğrulamasıyla korunur; buradaki kullanıcı parolası doğrulanmış kişidir
        _user = http.HttpContext?.User ?? new ClaimsPrincipal();
    }

    private string UserId => _user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new McpException("Kimlik doğrulanamadı.");

    // ---------------------------------------------------------------- hizmetleri_listele

    [McpServerTool(Name = "hizmetleri_listele", ReadOnly = true)]
    [Description("Kliniklerin sunduğu hizmetleri listeler (hizmet numarası, ad, süre, ücret). " +
                 "Randevu için gereken hizmetId değerini buradan öğrenin.")]
    public async Task<string> HizmetleriListele(
        [Description("İsteğe bağlı: yalnızca bu klinikteki hizmetler")] int? klinikId = null)
    {
        var query = _db.Services.AsNoTracking().AsQueryable();
        if (klinikId.HasValue) query = query.Where(s => s.ClinicId == klinikId.Value);

        var services = await query.OrderBy(s => s.Clinic!.Name).ThenBy(s => s.Name)
            .Select(Projections.AsService).ToListAsync();
        if (services.Count == 0) throw new McpException("Hizmet bulunamadı.");

        var sb = new StringBuilder();
        foreach (var s in services)
            sb.AppendLine($"hizmetId={s.Id} | {s.Name} | {s.ClinicName} (klinikId={s.ClinicId}) | {s.DurationMinutes} dk | {Money(s.Price)}");
        return sb.ToString().TrimEnd();
    }

    // ---------------------------------------------------------------- uygun_saatler

    [McpServerTool(Name = "uygun_saatler", ReadOnly = true)]
    [Description("Bir hizmet için seçilen günde boş saati olan hekimleri ve boş saatlerini listeler. " +
                 "Tarih bugünden itibaren en fazla 30 gün sonrası olabilir.")]
    public async Task<string> UygunSaatler(
        [Description("Hizmet numarası (hizmetleri_listele aracından)")] int hizmetId,
        [Description("Tarih, YYYY-AA-GG biçiminde (ör. 2026-12-28)")] string tarih,
        [Description("İsteğe bağlı: kendi hayvanınızın adı. Verilirse hayvanın o günkü diğer randevuları da dikkate alınır.")]
        string? hayvanAdi = null,
        [Description("İsteğe bağlı: hayvan numarası (aynı adda birden fazla hayvan varsa)")] int? hayvanId = null)
    {
        var day = ParseDate(tarih, withTime: false).Date;
        if (BookingService.DateRangeError(day) is { } rangeError) throw new McpException(rangeError);

        var service = await _db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == hizmetId)
            ?? throw new McpException($"{hizmetId} numaralı hizmet bulunamadı. hizmetleri_listele aracına bakın.");

        // Hayvan verilirse yalnızca kullanıcının kendi hayvanı olabilir (başkasının randevu bilgisi sezdirilmez)
        int? petId = null;
        if (!string.IsNullOrWhiteSpace(hayvanAdi) || hayvanId.HasValue)
        {
            Require(Roles.Uye);
            petId = (await FindPetAsync(hayvanAdi, hayvanId, adminSeesAll: false)).Id;
        }

        var vets = await _booking.GetAvailableVeterinariansAsync(service, day, petId);
        return DescribeAvailability(service, day, vets);
    }

    // ---------------------------------------------------------------- asi_takvimi

    [McpServerTool(Name = "asi_takvimi", ReadOnly = true)]
    [Description("Evcil hayvanın aşı karnesini döner: yaklaşan/gecikmiş aşılar ve geçmişte yapılan tüm aşılar. " +
                 "Üye yalnızca kendi hayvanlarını sorgulayabilir.")]
    public async Task<string> AsiTakvimi(
        [Description("Hayvanın adı (ör. Pamuk)")] string? hayvanAdi = null,
        [Description("İsteğe bağlı: hayvan numarası (aynı adda birden fazla hayvan varsa)")] int? hayvanId = null)
    {
        Require(Roles.Uye, Roles.Admin);
        var pet = await FindPetAsync(hayvanAdi, hayvanId, adminSeesAll: true);

        var vaccinations = await _db.Vaccinations.AsNoTracking().Where(v => v.PetId == pet.Id).ToListAsync();
        var card = VaccinationDto.Card(vaccinations);

        var sb = new StringBuilder();
        sb.AppendLine($"{pet.Name} ({pet.Species}{(pet.Breed != null ? ", " + pet.Breed : "")}, {PetAge.Describe(pet.BirthDate)}) — aşı karnesi");
        if (card.Count == 0)
        {
            sb.Append("Bu hayvan için kayıtlı aşı yok.");
            return sb.ToString();
        }

        // Yaklaşan: her aşının yalnızca son dozu ve sonraki doz tarihi olanlar (gecikenler de burada, en başta)
        var upcoming = card.Where(v => v.Status is VaccineDueState.Overdue or VaccineDueState.DueSoon or VaccineDueState.UpToDate)
            .OrderBy(v => v.NextDueDate).ToList();
        sb.AppendLine();
        sb.AppendLine("YAKLAŞAN AŞILAR:");
        if (upcoming.Count == 0) sb.AppendLine("- Planlanmış sonraki doz yok.");
        foreach (var v in upcoming)
            sb.AppendLine($"- {v.VaccineName}: sonraki doz {v.NextDueDate:yyyy-MM-dd} — {VaccineSchedule.Badge(v.Status).Text}");

        sb.AppendLine();
        sb.AppendLine("GEÇMİŞ AŞILAR (yeniden eskiye):");
        foreach (var v in card)
            sb.AppendLine($"- {v.VaccineName}: {v.DateGiven:yyyy-MM-dd} tarihinde yapıldı" +
                          (v.Status == VaccineDueState.Renewed ? " (daha yeni doz yapıldı)" : ""));
        return sb.ToString().TrimEnd();
    }

    // ---------------------------------------------------------------- randevu_olustur

    [McpServerTool(Name = "randevu_olustur", Destructive = false, Idempotent = false)]
    [Description("Üyenin kendi hayvanı için 'Bekliyor' durumunda randevu talebi oluşturur (veteriner onaylayacaktır). " +
                 "Saat uygun değilse nedenini ve o günün boş saatlerini açıklar. Yalnızca Üye rolü kullanabilir.")]
    public async Task<string> RandevuOlustur(
        [Description("Hizmet numarası (hizmetleri_listele aracından)")] int hizmetId,
        [Description("Hekim numarası (uygun_saatler aracından)")] int hekimId,
        [Description("Randevu başlangıcı, YYYY-AA-GGTSS:DD biçiminde (ör. 2026-12-28T10:00). Boş saatlerden biri olmalıdır.")] string baslangic,
        [Description("Kendi hayvanınızın adı (ör. Pamuk)")] string? hayvanAdi = null,
        [Description("İsteğe bağlı: hayvan numarası (aynı adda birden fazla hayvan varsa)")] int? hayvanId = null)
    {
        Require(Roles.Uye);
        var start = ParseDate(baslangic, withTime: true);
        var pet = await FindPetAsync(hayvanAdi, hayvanId, adminSeesAll: false);

        // Asıl iş ve tüm kontroller BookingService'te: MVC sayfası ve REST API ile birebir aynı kural
        var result = await _booking.BookAsync(UserId, pet.Id, hizmetId, hekimId, start);

        switch (result.Status)
        {
            case BookingStatus.NotFound:
                throw new McpException("Randevu oluşturulamadı: hizmet ya da hekim bulunamadı, ya da bu hekim seçilen hizmeti vermiyor. " +
                                       "hizmetleri_listele ve uygun_saatler araçlarıyla geçerli numaraları öğrenin.");

            case BookingStatus.SlotUnavailable:
                throw new McpException(await ExplainUnavailableAsync(pet, hizmetId, start));

            default:
                var a = result.Appointment!;
                var details = await _db.Appointments.AsNoTracking().Where(x => x.Id == a.Id)
                    .Select(Projections.AsAppointment).FirstAsync();
                return $"Randevu talebiniz oluşturuldu (randevuNo={details.Id}). Durum: {AppointmentDisplay.Badge(details.Status).Text} — veteriner onaylayınca kesinleşir.\n" +
                       $"{details.PetName} | {details.ServiceName} | {details.VeterinarianName} ({details.ClinicName}) | " +
                       $"{details.StartTime:yyyy-MM-dd HH:mm}–{details.EndTime:HH:mm} | {Money(details.Price)}";
        }
    }

    // ---------------------------------------------------------------- randevularim

    [McpServerTool(Name = "randevularim", ReadOnly = true)]
    [Description("Kullanıcının kendi randevularını listeler (yaklaşanlar önce). Yalnızca Üye rolü kullanabilir.")]
    public async Task<string> Randevularim(
        [Description("true ise yalnızca onay bekleyen ve onaylanmış (iptal edilebilir) randevular")] bool sadeceAktif = false)
    {
        Require(Roles.Uye);

        var query = _db.Appointments.AsNoTracking().Where(a => a.Pet!.OwnerId == UserId);
        if (sadeceAktif)
            query = query.Where(a => a.Status == AppointmentStatus.Bekliyor || a.Status == AppointmentStatus.Onaylandi);

        var list = await query.OrderByDescending(a => a.StartTime).Take(30).Select(Projections.AsAppointment).ToListAsync();
        if (list.Count == 0) return "Randevunuz bulunmuyor.";

        var sb = new StringBuilder();
        foreach (var a in list)
            sb.AppendLine($"randevuNo={a.Id} | {a.StartTime:yyyy-MM-dd HH:mm}–{a.EndTime:HH:mm} | {a.PetName} | {a.ServiceName} | " +
                          $"{a.VeterinarianName} ({a.ClinicName}) | {AppointmentDisplay.Badge(a.Status).Text}" +
                          (string.IsNullOrEmpty(a.StatusReason) ? "" : $" ({a.StatusReason})"));
        return sb.ToString().TrimEnd();
    }

    // ---------------------------------------------------------------- randevu_iptal

    [McpServerTool(Name = "randevu_iptal", Destructive = true)]
    [Description("Kullanıcının kendi, henüz gerçekleşmemiş randevusunu iptal eder. Yalnızca Üye rolü kullanabilir.")]
    public async Task<string> RandevuIptal(
        [Description("Randevu numarası (randevularim aracından)")] int randevuNo)
    {
        Require(Roles.Uye);

        return await _booking.CancelAsync(UserId, randevuNo) switch
        {
            CancelStatus.Cancelled => $"{randevuNo} numaralı randevu iptal edildi.",
            CancelStatus.NotActive => throw new McpException("Bu randevu iptal edilemez: zaten sonuçlanmış (reddedilmiş, tamamlanmış ya da iptal edilmiş)."),
            CancelStatus.InPast => throw new McpException("Geçmiş bir randevu iptal edilemez."),
            _ => throw new McpException($"{randevuNo} numaralı randevu bulunamadı. Yalnızca kendi randevularınızı iptal edebilirsiniz.")
        };
    }

    // ================================================================ yardımcılar

    // Aracı çağıran kullanıcının rolü uygun değilse nedenini söyleyerek reddeder
    private void Require(params string[] roles)
    {
        if (roles.Any(_user.IsInRole)) return;
        var mine = string.Join(", ", _user.FindAll(ClaimTypes.Role).Select(c => c.Value));
        throw new McpException($"Bu araç yalnızca {string.Join(" veya ", roles)} rolündeki kullanıcılar içindir (sizin rolünüz: {(mine == "" ? "yok" : mine)}).");
    }

    // Hayvanı ada ya da numaraya göre bulur. Üye yalnızca kendi hayvanlarını görür; başkasının hayvanı
    // "bulunamadı" gibi davranır. adminSeesAll ise Admin tüm hayvanları görebilir (REST API ile aynı kural).
    private async Task<Pet> FindPetAsync(string? name, int? id, bool adminSeesAll)
    {
        var query = _db.Pets.AsNoTracking().Include(p => p.Owner).AsQueryable();
        var seesAll = adminSeesAll && _user.IsInRole(Roles.Admin);
        if (!seesAll) query = query.Where(p => p.OwnerId == UserId);
        var pets = await query.OrderBy(p => p.Name).ToListAsync();

        if (string.IsNullOrWhiteSpace(name) && !id.HasValue)
            throw new McpException("Hayvanın adını (hayvanAdi) ya da numarasını (hayvanId) belirtin." + MyPets(pets, seesAll));

        // Ad karşılaştırması Türkçe kurallarıyla, büyük/küçük harf gözetmeden bellekte yapılır
        // (SQLite 'İ/i' harflerini doğru karşılaştırmaz); bir kullanıcının hayvan sayısı küçüktür
        var matches = pets.Where(p => id.HasValue
            ? p.Id == id.Value
            : Tr.CompareInfo.Compare(p.Name.Trim(), name!.Trim(), CompareOptions.IgnoreCase) == 0).ToList();

        if (matches.Count == 0)
            throw new McpException($"'{name ?? id.ToString()}' ile eşleşen hayvan bulunamadı." + MyPets(pets, seesAll));
        if (matches.Count > 1)
            throw new McpException($"'{name}' adıyla birden fazla hayvan var; hayvanId belirtin: " +
                                   string.Join("; ", matches.Select(p => $"hayvanId={p.Id} ({p.Species}, sahibi {p.Owner?.FullName})")));
        return matches[0];
    }

    private static string MyPets(List<Pet> pets, bool all) =>
        pets.Count == 0
            ? " Kayıtlı hayvan yok."
            : (all ? " Kayıtlı hayvanlar: " : " Hayvanlarınız: ") + string.Join(", ", pets.Select(p => $"{p.Name} (hayvanId={p.Id})"));

    // "2026-12-28" ya da "2026-12-28T10:00" (Türkçe 28.12.2026 10:00 de kabul edilir); saniye atılır
    private static DateTime ParseDate(string? text, bool withTime)
    {
        var ok = DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
                 || DateTime.TryParse(text, Tr, DateTimeStyles.None, out value);
        if (!ok)
            throw new McpException(withTime
                ? "Başlangıç saati anlaşılamadı. YYYY-AA-GGTSS:DD biçiminde yazın (ör. 2026-12-28T10:00)."
                : "Tarih anlaşılamadı. YYYY-AA-GG biçiminde yazın (ör. 2026-12-28).");
        if (withTime && value.TimeOfDay == TimeSpan.Zero && !text!.Contains(':'))
            throw new McpException("Başlangıç saati eksik. Tarihle birlikte saati de yazın (ör. 2026-12-28T10:00).");
        return new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0);
    }

    // Saat neden uygun değil? Nedeni söyler ve yeniden denenebilsin diye o günün boş saatlerini ekler
    private async Task<string> ExplainUnavailableAsync(Pet pet, int serviceId, DateTime start)
    {
        string reason;
        if (start <= DateTime.Now)
            reason = "seçilen saat geçmişte";
        else if (BookingService.DateRangeError(start) is { } rangeError)
            reason = rangeError.TrimEnd('.').ToLower(Tr);
        else
            reason = "seçilen saat dolu (hekimin ya da hayvanın o saatte başka randevusu var) ya da hekimin çalışma saatleri / hizmet süresi dışında";

        var message = $"Randevu oluşturulamadı: {reason}.";

        var service = await _db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId);
        if (service != null && BookingService.DateRangeError(start) == null)
        {
            var vets = await _booking.GetAvailableVeterinariansAsync(service, start.Date, pet.Id);
            message += "\n" + DescribeAvailability(service, start.Date, vets);
        }
        return message;
    }

    private static string DescribeAvailability(Service service, DateTime day, List<AvailableVeterinarianDto> vets)
    {
        var header = $"{day:yyyy-MM-dd} {day.ToString("dddd", Tr)} — {service.Name} ({service.DurationMinutes} dk, {Money(service.Price)})";
        if (vets.Count == 0)
            return $"{header}: bu tarihte bu hizmet için boş saat yok. Başka bir gün deneyin.";

        var sb = new StringBuilder($"{header} için uygun hekimler:\n");
        foreach (var v in vets)
            sb.AppendLine($"• {v.FullName} (hekimId={v.Id}{(string.IsNullOrEmpty(v.Specialties) ? "" : ", " + v.Specialties)}) — " +
                          $"{v.FreeSlotCount} boş saat: {string.Join(", ", v.Slots.Select(s => s.ToString("HH:mm")))}");
        return sb.ToString().TrimEnd();
    }

    private static string Money(decimal price) => price.ToString("N2", Tr) + " TL";
}
