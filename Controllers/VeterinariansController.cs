using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Controllers;

// Veteriner hekim yönetimi: CRUD + hizmet atama + haftalık çalışma saatleri. Yalnızca Admin.
[Authorize(Roles = Roles.Admin)]
public class VeterinariansController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public VeterinariansController(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    // READ: liste (isteğe bağlı klinik filtresi)
    public async Task<IActionResult> Index(int? clinicId)
    {
        var query = _db.Veterinarians
            .Include(v => v.Clinic)
            .Include(v => v.User)
            .Include(v => v.VeterinarianServices).ThenInclude(vs => vs.Service)
            .Include(v => v.Availabilities)
            .AsNoTracking()
            .AsSplitQuery()
            .AsQueryable();

        if (clinicId.HasValue)
            query = query.Where(v => v.ClinicId == clinicId.Value);

        await LoadClinicsAsync(clinicId);
        ViewBag.SelectedClinicId = clinicId;
        return View(await query.OrderBy(v => v.Clinic!.Name).ThenBy(v => v.FullName).ToListAsync());
    }

    // READ: detay
    public async Task<IActionResult> Details(int id)
    {
        var vet = await _db.Veterinarians
            .Include(v => v.Clinic)
            .Include(v => v.User)
            .Include(v => v.VeterinarianServices).ThenInclude(vs => vs.Service)
            .Include(v => v.Availabilities)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(v => v.Id == id);
        return vet == null ? NotFound() : View(vet);
    }

    // CREATE
    public async Task<IActionResult> Create(int? clinicId)
    {
        await LoadFormDataAsync(clinicId);
        return View(new VeterinarianFormViewModel { ClinicId = clinicId ?? 0 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(VeterinarianFormViewModel model)
    {
        // Hekimin sisteme giriş yapabilmesi için hesap bilgileri yeni kayıtta zorunlu
        if (string.IsNullOrWhiteSpace(model.Email))
            ModelState.AddModelError(nameof(model.Email), "Giriş e-postası zorunludur.");
        else if (await _userManager.FindByEmailAsync(model.Email) != null)
            ModelState.AddModelError(nameof(model.Email), "Bu e-posta ile kayıtlı bir kullanıcı zaten var.");
        if (string.IsNullOrWhiteSpace(model.Password))
            ModelState.AddModelError(nameof(model.Password), "Şifre zorunludur.");

        await ValidateClinicAndServicesAsync(model);
        if (!ModelState.IsValid)
        {
            await LoadFormDataAsync(model.ClinicId);
            return View(model);
        }

        // Kullanıcı hesabı ve hekim kaydı birlikte oluşur: biri başarısız olursa ikisi de geri alınır
        await using var tx = await _db.Database.BeginTransactionAsync();

        var user = new ApplicationUser
        {
            UserName = model.Email, Email = model.Email, FullName = model.FullName, EmailConfirmed = true
        };
        var result = await _userManager.CreateAsync(user, model.Password!);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            await LoadFormDataAsync(model.ClinicId);
            return View(model);
        }
        await _userManager.AddToRoleAsync(user, Roles.Veteriner);

        var vet = new Veterinarian
        {
            FullName = model.FullName,
            Specialties = model.Specialties,
            ClinicId = model.ClinicId,
            UserId = user.Id
        };
        foreach (var serviceId in model.SelectedServiceIds.Distinct())
            vet.VeterinarianServices.Add(new VeterinarianService { ServiceId = serviceId });

        _db.Veterinarians.Add(vet);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        TempData["Success"] = "Hekim eklendi. Şimdi çalışma saatlerini belirleyebilirsiniz.";
        return RedirectToAction(nameof(Schedule), new { id = vet.Id });
    }

    // UPDATE
    public async Task<IActionResult> Edit(int id)
    {
        var vet = await _db.Veterinarians
            .Include(v => v.User)
            .Include(v => v.VeterinarianServices)
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null) return NotFound();

        var model = new VeterinarianFormViewModel
        {
            Id = vet.Id,
            FullName = vet.FullName,
            Specialties = vet.Specialties,
            ClinicId = vet.ClinicId,
            Email = vet.User?.Email, // yalnızca gösterim için
            SelectedServiceIds = vet.VeterinarianServices.Select(vs => vs.ServiceId).ToList()
        };
        await LoadFormDataAsync(vet.ClinicId);
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, VeterinarianFormViewModel model)
    {
        if (id != model.Id) return NotFound();

        // Düzenlemede hesap bilgileri değiştirilmez; bu alanların doğrulama hataları yok sayılır
        ModelState.Remove(nameof(model.Email));
        ModelState.Remove(nameof(model.Password));

        await ValidateClinicAndServicesAsync(model);
        if (!ModelState.IsValid)
        {
            await LoadFormDataAsync(model.ClinicId);
            return View(model);
        }

        var vet = await _db.Veterinarians
            .Include(v => v.User)
            .Include(v => v.VeterinarianServices)
            .FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null) return NotFound();

        vet.FullName = model.FullName;
        vet.Specialties = model.Specialties;
        vet.ClinicId = model.ClinicId;
        if (vet.User != null) vet.User.FullName = model.FullName; // giriş hesabındaki ad da güncel kalsın

        // Çoka-çok ilişkiyi senkronize et: seçimden çıkarılanları sil, yeni seçilenleri ekle
        var selected = model.SelectedServiceIds.ToHashSet();
        var removed = vet.VeterinarianServices.Where(vs => !selected.Contains(vs.ServiceId)).ToList();
        _db.VeterinarianServices.RemoveRange(removed);

        var existing = vet.VeterinarianServices.Select(vs => vs.ServiceId).ToHashSet();
        foreach (var serviceId in selected.Where(sid => !existing.Contains(sid)))
            vet.VeterinarianServices.Add(new VeterinarianService { ServiceId = serviceId });

        await _db.SaveChangesAsync();
        TempData["Success"] = "Hekim güncellendi.";
        return RedirectToAction(nameof(Index), new { clinicId = vet.ClinicId });
    }

    // DELETE
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var vet = await _db.Veterinarians.FindAsync(id);
        if (vet == null) return NotFound();

        if (await _db.Appointments.AnyAsync(a => a.VeterinarianId == id))
        {
            TempData["Error"] = "Bu hekime ait randevular olduğu için silinemez.";
            return RedirectToAction(nameof(Index), new { clinicId = vet.ClinicId });
        }

        await using var tx = await _db.Database.BeginTransactionAsync();

        // Hizmet atamaları ve çalışma saatleri cascade ile silinir
        _db.Veterinarians.Remove(vet);
        await _db.SaveChangesAsync();

        // Hekimin giriş hesabı da silinir; aksi halde "Veteriner" rolünde sahipsiz bir hesap kalır
        if (vet.UserId != null && await _userManager.FindByIdAsync(vet.UserId) is { } user)
            await _userManager.DeleteAsync(user);

        await tx.CommitAsync();
        TempData["Success"] = "Hekim ve giriş hesabı silindi.";
        return RedirectToAction(nameof(Index), new { clinicId = vet.ClinicId });
    }

    // ÇALIŞMA SAATLERİ: listele + ekleme formu
    public async Task<IActionResult> Schedule(int id)
    {
        var vet = await LoadVetWithScheduleAsync(id);
        if (vet == null) return NotFound();

        var model = new ScheduleViewModel
        {
            Veterinarian = vet,
            NewSlot = new AvailabilityInput { StartTime = vet.Clinic!.OpenTime, EndTime = vet.Clinic.CloseTime }
        };
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAvailability(int id, [Bind(Prefix = "NewSlot")] AvailabilityInput input)
    {
        var vet = await LoadVetWithScheduleAsync(id);
        if (vet == null) return NotFound();
        var clinic = vet.Clinic!;

        if (input.Days.Count == 0)
            ModelState.AddModelError(string.Empty, "En az bir gün seçiniz.");
        if (input.EndTime <= input.StartTime)
            ModelState.AddModelError(string.Empty, "Bitiş saati başlangıç saatinden sonra olmalıdır.");
        else if (input.StartTime < clinic.OpenTime || input.EndTime > clinic.CloseTime)
            ModelState.AddModelError(string.Empty,
                $"Çalışma saatleri klinik saatleri ({clinic.OpenTime:HH:mm} - {clinic.CloseTime:HH:mm}) içinde olmalıdır.");

        // Aynı gün çakışan aralık var mı? İki aralık, biri diğeri bitmeden başlıyorsa çakışır.
        foreach (var day in input.Days.Distinct())
        {
            var overlaps = vet.Availabilities.Any(a =>
                a.DayOfWeek == day && a.StartTime < input.EndTime && input.StartTime < a.EndTime);
            if (overlaps)
                ModelState.AddModelError(string.Empty, $"{TurkishDays.Name(day)} günü mevcut bir aralıkla çakışıyor.");
        }

        if (!ModelState.IsValid)
            return View(nameof(Schedule), new ScheduleViewModel { Veterinarian = vet, NewSlot = input });

        foreach (var day in input.Days.Distinct())
        {
            _db.VetAvailabilities.Add(new VetAvailability
            {
                VeterinarianId = vet.Id, DayOfWeek = day, StartTime = input.StartTime, EndTime = input.EndTime
            });
        }
        await _db.SaveChangesAsync();

        TempData["Success"] = "Çalışma saatleri eklendi.";
        return RedirectToAction(nameof(Schedule), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAvailability(int availabilityId)
    {
        var slot = await _db.VetAvailabilities.FindAsync(availabilityId);
        if (slot == null) return NotFound();

        _db.VetAvailabilities.Remove(slot);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Çalışma aralığı silindi.";
        return RedirectToAction(nameof(Schedule), new { id = slot.VeterinarianId });
    }

    // --- Yardımcı metotlar ---

    private Task<Veterinarian?> LoadVetWithScheduleAsync(int id) =>
        _db.Veterinarians
            .Include(v => v.Clinic)
            .Include(v => v.Availabilities)
            .FirstOrDefaultAsync(v => v.Id == id);

    // Klinik var mı, seçilen hizmetler o kliniğe mi ait?
    private async Task ValidateClinicAndServicesAsync(VeterinarianFormViewModel model)
    {
        if (!await _db.Clinics.AnyAsync(c => c.Id == model.ClinicId))
        {
            ModelState.AddModelError(nameof(model.ClinicId), "Lütfen bir klinik seçiniz.");
            return;
        }

        var ids = model.SelectedServiceIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            ModelState.AddModelError(nameof(model.SelectedServiceIds), "En az bir hizmet seçiniz.");
            return;
        }

        // Tarayıcıdan gelen veriye güvenilmez: başka kliniğin hizmeti gönderilmiş olabilir
        var validCount = await _db.Services.CountAsync(s => ids.Contains(s.Id) && s.ClinicId == model.ClinicId);
        if (validCount != ids.Count)
            ModelState.AddModelError(nameof(model.SelectedServiceIds), "Seçilen hizmetler hekimin kliniğine ait olmalıdır.");
    }

    private async Task LoadClinicsAsync(int? selectedId)
    {
        var clinics = await _db.Clinics.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
        ViewBag.Clinics = new SelectList(clinics, "Id", "Name", selectedId);
    }

    // Form için klinik listesi + tüm hizmetler (tarayıcıda seçilen kliniğe göre filtrelenir)
    private async Task LoadFormDataAsync(int? selectedClinicId)
    {
        await LoadClinicsAsync(selectedClinicId);
        ViewBag.Services = await _db.Services.AsNoTracking().OrderBy(s => s.Name).ToListAsync();
    }
}
