using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Controllers;

// Yönetim paneli ana sayfası: yalnızca Admin rolü girebilir
[Authorize(Roles = Roles.Admin)]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _db;

    public AdminController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var model = new AdminDashboardViewModel
        {
            ClinicCount = await _db.Clinics.CountAsync(),
            ServiceCount = await _db.Services.CountAsync(),
            VeterinarianCount = await _db.Veterinarians.CountAsync(),
            PetCount = await _db.Pets.CountAsync(),
            PendingAppointmentCount = await _db.Appointments
                .CountAsync(a => a.Status == AppointmentStatus.Bekliyor)
        };
        return View(model);
    }
}
