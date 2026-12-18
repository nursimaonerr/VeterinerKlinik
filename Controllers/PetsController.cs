using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Helpers;
using VeterinerKlinik.Models.Entities;
using VeterinerKlinik.Models.ViewModels;

namespace VeterinerKlinik.Controllers;

// Evcil hayvan ve aşı karnesi yönetimi.
// Üye yalnızca kendi hayvanlarını görür ve yönetir; Admin tüm hayvanları görebilir.
[Authorize(Roles = Roles.Admin + "," + Roles.Uye)]
public class PetsController : Controller
{
    private const long MaxPhotoBytes = 2 * 1024 * 1024; // 2 MB
    private const string PhotoUrlPrefix = "/uploads/pets/";
    private static readonly string[] AllowedPhotoExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _env;

    public PetsController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IWebHostEnvironment env)
    {
        _db = db;
        _userManager = userManager;
        _env = env;
    }

    private string CurrentUserId => _userManager.GetUserId(User)!;
    private bool IsAdmin => User.IsInRole(Roles.Admin);

    // Yetki kuralı tek yerde: başka üyenin hayvanı bu sorguda hiç görünmez (id ile erişilse bile NotFound)
    private IQueryable<Pet> VisiblePets() =>
        IsAdmin ? _db.Pets : _db.Pets.Where(p => p.OwnerId == CurrentUserId);

    // READ: liste (Admin için arama)
    public async Task<IActionResult> Index(string? q)
    {
        var query = VisiblePets()
            .Include(p => p.Owner)
            .Include(p => p.Vaccinations)
            .AsNoTracking()
            .AsSplitQuery();

        if (IsAdmin && !string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(p => p.Name.Contains(term)
                                     || p.Owner!.FullName.Contains(term)
                                     || p.Owner.Email!.Contains(term));
        }

        ViewBag.Query = q;
        return View(await query.OrderBy(p => p.Name).ToListAsync());
    }

    // READ: detay + aşı karnesi
    public async Task<IActionResult> Details(int id)
    {
        var pet = await LoadPetWithVaccinationsAsync(id);
        return pet == null ? NotFound() : View(new PetDetailsViewModel { Pet = pet });
    }

    // CREATE: hayvanı yalnızca üye kendi adına ekler (Admin'in hayvanı olmaz)
    [Authorize(Roles = Roles.Uye)]
    public IActionResult Create() => View(new PetFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = Roles.Uye)]
    public async Task<IActionResult> Create(PetFormViewModel model)
    {
        ValidatePhoto(model.Photo);
        if (!ModelState.IsValid) return View(model);

        var pet = new Pet { OwnerId = CurrentUserId };
        ApplyForm(model, pet);
        if (model.Photo is { Length: > 0 })
            pet.PhotoPath = await SavePhotoAsync(model.Photo);

        _db.Pets.Add(pet);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"{pet.Name} eklendi. Aşı kayıtlarını bu sayfadan girebilirsiniz.";
        return RedirectToAction(nameof(Details), new { id = pet.Id });
    }

    // UPDATE
    public async Task<IActionResult> Edit(int id)
    {
        var pet = await VisiblePets().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return NotFound();

        return View(new PetFormViewModel
        {
            Id = pet.Id,
            Name = pet.Name,
            Species = pet.Species,
            Breed = pet.Breed,
            BirthDate = pet.BirthDate,
            WeightKg = pet.WeightKg,
            ExistingPhotoPath = pet.PhotoPath
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PetFormViewModel model)
    {
        if (id != model.Id) return NotFound();

        var pet = await VisiblePets().FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return NotFound();

        ValidatePhoto(model.Photo);
        if (!ModelState.IsValid)
        {
            model.ExistingPhotoPath = pet.PhotoPath;
            return View(model);
        }

        ApplyForm(model, pet);

        // Yeni fotoğraf yüklendiyse eskisinin yerini alır; yüklenmediyse "kaldır" seçeneğine bakılır
        string? oldPhoto = null;
        if (model.Photo is { Length: > 0 })
        {
            oldPhoto = pet.PhotoPath;
            pet.PhotoPath = await SavePhotoAsync(model.Photo);
        }
        else if (model.RemovePhoto)
        {
            oldPhoto = pet.PhotoPath;
            pet.PhotoPath = null;
        }

        await _db.SaveChangesAsync();
        DeletePhotoFile(oldPhoto); // dosya, veritabanı kaydı başarılı olduktan sonra silinir

        TempData["Success"] = $"{pet.Name} güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // DELETE
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var pet = await VisiblePets().FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return NotFound();

        // Randevu geçmişi hasta takibi için saklanır; randevusu olan hayvan silinemez
        if (await _db.Appointments.AnyAsync(a => a.PetId == id))
        {
            TempData["Error"] = $"{pet.Name} için randevu kaydı olduğu için silinemez.";
            return RedirectToAction(nameof(Details), new { id });
        }

        _db.Pets.Remove(pet); // aşı kayıtları cascade ile silinir
        await _db.SaveChangesAsync();
        DeletePhotoFile(pet.PhotoPath);

        TempData["Success"] = $"{pet.Name} silindi.";
        return RedirectToAction(nameof(Index));
    }

    // AŞI EKLE
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddVaccination(int id, [Bind(Prefix = "NewVaccination")] VaccinationInput input)
    {
        var pet = await LoadPetWithVaccinationsAsync(id);
        if (pet == null) return NotFound();

        VaccinationRules.Validate(ModelState, input, pet);
        if (!ModelState.IsValid)
            return View(nameof(Details), new PetDetailsViewModel { Pet = pet, NewVaccination = input });

        _db.Vaccinations.Add(new Vaccination
        {
            PetId = pet.Id,
            VaccineName = input.VaccineName.Trim(),
            DateGiven = input.DateGiven.Date,
            NextDueDate = input.NextDueDate?.Date
        });
        await _db.SaveChangesAsync();

        TempData["Success"] = "Aşı kaydı eklendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // AŞI DÜZENLE (1/2): mevcut kaydı forma doldurur. Hayvanı göremeyen kullanıcı kaydı da göremez (NotFound).
    public async Task<IActionResult> EditVaccination(int vaccinationId)
    {
        var vaccination = await _db.Vaccinations.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == vaccinationId && VisiblePets().Any(p => p.Id == v.PetId));
        if (vaccination == null) return NotFound();

        var pet = await VisiblePets().AsNoTracking().FirstAsync(p => p.Id == vaccination.PetId);
        return View(new VaccinationEditViewModel
        {
            VaccinationId = vaccination.Id,
            PetId = pet.Id,
            PetName = pet.Name,
            Input = new VaccinationInput
            {
                VaccineName = vaccination.VaccineName,
                DateGiven = vaccination.DateGiven,
                NextDueDate = vaccination.NextDueDate
            }
        });
    }

    // AŞI DÜZENLE (2/2): doğrular ve kaydeder (kurallar ekleme ile aynıdır: VaccinationRules)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditVaccination(int vaccinationId, [Bind(Prefix = "Input")] VaccinationInput input)
    {
        var vaccination = await _db.Vaccinations
            .FirstOrDefaultAsync(v => v.Id == vaccinationId && VisiblePets().Any(p => p.Id == v.PetId));
        if (vaccination == null) return NotFound();

        var pet = await VisiblePets().AsNoTracking().FirstAsync(p => p.Id == vaccination.PetId);

        VaccinationRules.Validate(ModelState, input, pet, prefix: "Input");
        if (!ModelState.IsValid)
            return View(new VaccinationEditViewModel
            {
                VaccinationId = vaccination.Id, PetId = pet.Id, PetName = pet.Name, Input = input
            });

        vaccination.VaccineName = input.VaccineName.Trim();
        vaccination.DateGiven = input.DateGiven.Date;
        vaccination.NextDueDate = input.NextDueDate?.Date;
        await _db.SaveChangesAsync();

        TempData["Success"] = "Aşı kaydı güncellendi.";
        return RedirectToAction(nameof(Details), new { id = pet.Id });
    }

    // AŞI SİL
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteVaccination(int vaccinationId)
    {
        // Aşı, ancak hayvanı görebilen kullanıcı tarafından silinebilir
        var vaccination = await _db.Vaccinations
            .FirstOrDefaultAsync(v => v.Id == vaccinationId && VisiblePets().Any(p => p.Id == v.PetId));
        if (vaccination == null) return NotFound();

        _db.Vaccinations.Remove(vaccination);
        await _db.SaveChangesAsync();

        TempData["Success"] = "Aşı kaydı silindi.";
        return RedirectToAction(nameof(Details), new { id = vaccination.PetId });
    }

    // --- Yardımcı metotlar ---

    private Task<Pet?> LoadPetWithVaccinationsAsync(int id) =>
        VisiblePets()
            .Include(p => p.Owner)
            .Include(p => p.Vaccinations)
            // Muayene geçmişi: yalnızca tamamlanmış randevular
            .Include(p => p.Appointments.Where(a => a.Status == AppointmentStatus.Tamamlandi))
                .ThenInclude(a => a.Service)
            .Include(p => p.Appointments.Where(a => a.Status == AppointmentStatus.Tamamlandi))
                .ThenInclude(a => a.Veterinarian)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

    private static void ApplyForm(PetFormViewModel model, Pet pet)
    {
        pet.Name = model.Name.Trim();
        pet.Species = model.Species.Trim();
        pet.Breed = string.IsNullOrWhiteSpace(model.Breed) ? null : model.Breed.Trim();
        pet.BirthDate = model.BirthDate.Date;
        pet.WeightKg = model.WeightKg!.Value;
    }

    private void ValidatePhoto(IFormFile? photo)
    {
        if (photo == null || photo.Length == 0) return;

        var ext = Path.GetExtension(photo.FileName).ToLowerInvariant();
        if (!AllowedPhotoExtensions.Contains(ext))
            ModelState.AddModelError(nameof(PetFormViewModel.Photo), "Yalnızca JPG, PNG veya WEBP dosyası yükleyebilirsiniz.");
        else if (photo.Length > MaxPhotoBytes)
            ModelState.AddModelError(nameof(PetFormViewModel.Photo), "Fotoğraf en fazla 2 MB olabilir.");
    }

    private async Task<string> SavePhotoAsync(IFormFile photo)
    {
        var folder = Path.Combine(_env.WebRootPath, "uploads", "pets");
        Directory.CreateDirectory(folder);

        // Dosya adı kullanıcıdan alınmaz: rastgele ad hem çakışmayı hem "../" gibi yol hilelerini önler
        var fileName = Guid.NewGuid().ToString("N") + Path.GetExtension(photo.FileName).ToLowerInvariant();
        await using (var stream = System.IO.File.Create(Path.Combine(folder, fileName)))
            await photo.CopyToAsync(stream);

        return PhotoUrlPrefix + fileName;
    }

    private void DeletePhotoFile(string? photoPath)
    {
        if (string.IsNullOrEmpty(photoPath) || !photoPath.StartsWith(PhotoUrlPrefix)) return;

        var fullPath = Path.Combine(_env.WebRootPath, "uploads", "pets", Path.GetFileName(photoPath));
        if (System.IO.File.Exists(fullPath))
            System.IO.File.Delete(fullPath);
    }
}
