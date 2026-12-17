using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Api;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers.Api;

// Evcil hayvanlar ve aşı karnesi (salt okunur). Üye yalnızca kendi hayvanlarını görür; Admin hepsini.
//   GET /api/pets[?q=pamuk]
//   GET /api/pets/{id}
//   GET /api/pets/{id}/vaccinations
[ApiController]
[Authorize(Roles = Roles.Admin + "," + Roles.Uye)]
[Route("api/pets")]
public class PetsApiController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public PetsApiController(ApplicationDbContext db) => _db = db;

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool IsAdmin => User.IsInRole(Roles.Admin);

    // Yetki kuralı tek yerde: başkasının hayvanı bu sorguda hiç görünmez (id ile erişilse bile 404)
    private IQueryable<Pet> VisiblePets() =>
        IsAdmin ? _db.Pets : _db.Pets.Where(p => p.OwnerId == CurrentUserId);

    [HttpGet]
    public async Task<ActionResult<List<PetDto>>> GetAll(string? q)
    {
        var query = VisiblePets().Include(p => p.Owner).Include(p => p.Vaccinations).AsNoTracking().AsSplitQuery();
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(p => p.Name.Contains(q.Trim()) || p.Species.Contains(q.Trim()));

        var pets = await query.OrderBy(p => p.Name).ToListAsync();
        return pets.Select(p => PetDto.From(p, includeOwner: IsAdmin)).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PetDto>> GetById(int id)
    {
        var pet = await VisiblePets().Include(p => p.Owner).Include(p => p.Vaccinations)
            .AsNoTracking().AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id);
        return pet == null ? NotFound() : PetDto.From(pet, includeOwner: IsAdmin);
    }

    // Aşı karnesi: her aşının yalnızca son dozu "güncel/gecikti" durumu taşır, eskiler "Renewed" olur
    [HttpGet("{id:int}/vaccinations")]
    public async Task<ActionResult<List<VaccinationDto>>> GetVaccinations(int id)
    {
        var pet = await VisiblePets().Include(p => p.Vaccinations).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return NotFound();

        var latestIds = VaccineSchedule.LatestDoses(pet.Vaccinations).Select(v => v.Id).ToHashSet();
        return pet.Vaccinations
            .OrderByDescending(v => v.DateGiven).ThenByDescending(v => v.Id)
            .Select(v => VaccinationDto.From(v, latestIds))
            .ToList();
    }
}
