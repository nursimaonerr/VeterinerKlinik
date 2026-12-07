using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers;

// Klinik CRUD işlemleri: yalnızca Admin
[Authorize(Roles = Roles.Admin)]
public class ClinicsController : Controller
{
    private readonly ApplicationDbContext _db;

    public ClinicsController(ApplicationDbContext db) => _db = db;

    // READ: liste
    public async Task<IActionResult> Index()
    {
        var clinics = await _db.Clinics
            .Include(c => c.Services)
            .Include(c => c.Veterinarians)
            .AsNoTracking()
            .AsSplitQuery()
            .OrderBy(c => c.Name)
            .ToListAsync();
        return View(clinics);
    }

    // READ: detay
    public async Task<IActionResult> Details(int id)
    {
        var clinic = await _db.Clinics
            .Include(c => c.Services)
            .Include(c => c.Veterinarians)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id);
        return clinic == null ? NotFound() : View(clinic);
    }

    // CREATE
    public IActionResult Create() => View(new Clinic());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name,Address,Phone,OpenTime,CloseTime")] Clinic clinic)
    {
        ValidateTimes(clinic);
        if (!ModelState.IsValid) return View(clinic);

        _db.Clinics.Add(clinic);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Klinik eklendi.";
        return RedirectToAction(nameof(Index));
    }

    // UPDATE
    public async Task<IActionResult> Edit(int id)
    {
        var clinic = await _db.Clinics.FindAsync(id);
        return clinic == null ? NotFound() : View(clinic);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Address,Phone,OpenTime,CloseTime")] Clinic input)
    {
        if (id != input.Id) return NotFound();

        ValidateTimes(input);
        if (!ModelState.IsValid) return View(input);

        var clinic = await _db.Clinics.FindAsync(id);
        if (clinic == null) return NotFound();

        clinic.Name = input.Name;
        clinic.Address = input.Address;
        clinic.Phone = input.Phone;
        clinic.OpenTime = input.OpenTime;
        clinic.CloseTime = input.CloseTime;
        await _db.SaveChangesAsync();

        TempData["Success"] = "Klinik güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    // DELETE
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var clinic = await _db.Clinics.FindAsync(id);
        if (clinic == null) return NotFound();

        // Randevusu olan kliniğin silinmesi geçmiş kayıtları bozar
        var hasAppointments = await _db.Appointments
            .AnyAsync(a => a.Service!.ClinicId == id || a.Veterinarian!.ClinicId == id);
        if (hasAppointments)
        {
            TempData["Error"] = "Bu kliniğe ait randevular olduğu için silinemez.";
            return RedirectToAction(nameof(Index));
        }

        _db.Clinics.Remove(clinic); // hizmetler ve hekimler cascade ile silinir
        await _db.SaveChangesAsync();
        TempData["Success"] = "Klinik silindi.";
        return RedirectToAction(nameof(Index));
    }

    private void ValidateTimes(Clinic clinic)
    {
        if (clinic.CloseTime <= clinic.OpenTime)
            ModelState.AddModelError(nameof(Clinic.CloseTime), "Kapanış saati açılış saatinden sonra olmalıdır.");
    }
}
