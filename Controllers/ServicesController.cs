using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers;

// Hizmet CRUD işlemleri: yalnızca Admin
[Authorize(Roles = Roles.Admin)]
public class ServicesController : Controller
{
    private readonly ApplicationDbContext _db;

    public ServicesController(ApplicationDbContext db) => _db = db;

    // READ: liste (isteğe bağlı klinik filtresi)
    public async Task<IActionResult> Index(int? clinicId)
    {
        var query = _db.Services.Include(s => s.Clinic).AsNoTracking().AsQueryable();
        if (clinicId.HasValue)
            query = query.Where(s => s.ClinicId == clinicId.Value);

        await LoadClinicsAsync(clinicId);
        ViewBag.SelectedClinicId = clinicId;
        return View(await query.OrderBy(s => s.Clinic!.Name).ThenBy(s => s.Name).ToListAsync());
    }

    // CREATE
    public async Task<IActionResult> Create(int? clinicId)
    {
        await LoadClinicsAsync(clinicId);
        return View(new Service { ClinicId = clinicId ?? 0 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name,Description,DurationMinutes,Price,ClinicId")] Service service)
    {
        await ValidateClinicAsync(service);
        if (!ModelState.IsValid)
        {
            await LoadClinicsAsync(service.ClinicId);
            return View(service);
        }

        _db.Services.Add(service);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Hizmet eklendi.";
        return RedirectToAction(nameof(Index), new { clinicId = service.ClinicId });
    }

    // UPDATE
    public async Task<IActionResult> Edit(int id)
    {
        var service = await _db.Services.FindAsync(id);
        if (service == null) return NotFound();
        await LoadClinicsAsync(service.ClinicId);
        return View(service);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Description,DurationMinutes,Price,ClinicId")] Service input)
    {
        if (id != input.Id) return NotFound();

        await ValidateClinicAsync(input);
        if (!ModelState.IsValid)
        {
            await LoadClinicsAsync(input.ClinicId);
            return View(input);
        }

        var service = await _db.Services.FindAsync(id);
        if (service == null) return NotFound();

        service.Name = input.Name;
        service.Description = input.Description;
        service.DurationMinutes = input.DurationMinutes;
        service.Price = input.Price;
        service.ClinicId = input.ClinicId;
        await _db.SaveChangesAsync();

        TempData["Success"] = "Hizmet güncellendi.";
        return RedirectToAction(nameof(Index), new { clinicId = service.ClinicId });
    }

    // DELETE
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var service = await _db.Services.FindAsync(id);
        if (service == null) return NotFound();

        if (await _db.Appointments.AnyAsync(a => a.ServiceId == id))
        {
            TempData["Error"] = "Bu hizmete ait randevular olduğu için silinemez.";
            return RedirectToAction(nameof(Index), new { clinicId = service.ClinicId });
        }

        _db.Services.Remove(service);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Hizmet silindi.";
        return RedirectToAction(nameof(Index), new { clinicId = service.ClinicId });
    }

    // Seçilen klinik gerçekten var mı?
    private async Task ValidateClinicAsync(Service service)
    {
        if (!await _db.Clinics.AnyAsync(c => c.Id == service.ClinicId))
            ModelState.AddModelError(nameof(Service.ClinicId), "Lütfen bir klinik seçiniz.");
    }

    private async Task LoadClinicsAsync(int? selectedId)
    {
        var clinics = await _db.Clinics.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
        ViewBag.Clinics = new SelectList(clinics, "Id", "Name", selectedId);
    }
}
