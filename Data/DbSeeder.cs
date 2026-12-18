using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider sp, IConfiguration config)
    {
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();

        // 1) Roller
        foreach (var role in Roles.All)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        // 2) Admin kullanıcısı (e-posta ve şifre appsettings.json "Seed" bölümünden)
        var adminEmail = config["Seed:AdminEmail"] ?? "b241210052@sakarya.edu.tr";
        var adminPassword = config["Seed:AdminPassword"] ?? "sau";
        await EnsureUserAsync(userManager, adminEmail, "Sistem Yöneticisi", adminPassword, Roles.Admin);

        // 3) Örnek veriler (yalnızca veritabanı boşsa)
        if (await db.Clinics.AnyAsync()) return;

        var clinic = new Clinic
        {
            Name = "Pati Veteriner Kliniği",
            Address = "Serdivan / Sakarya",
            Phone = "02640000000",
            OpenTime = new TimeOnly(9, 0),
            CloseTime = new TimeOnly(18, 0)
        };
        db.Clinics.Add(clinic);

        var muayene = new Service { Clinic = clinic, Name = "Muayene", DurationMinutes = 30, Price = 500, Description = "Genel sağlık muayenesi" };
        var asi = new Service { Clinic = clinic, Name = "Aşı", DurationMinutes = 15, Price = 350, Description = "Rutin aşı uygulaması" };
        var kisirlastirma = new Service { Clinic = clinic, Name = "Kısırlaştırma", DurationMinutes = 90, Price = 2500, Description = "Cerrahi kısırlaştırma" };
        var dis = new Service { Clinic = clinic, Name = "Diş Temizliği", DurationMinutes = 45, Price = 1200, Description = "Diş taşı temizliği" };
        var tiras = new Service { Clinic = clinic, Name = "Tıraş ve Bakım", DurationMinutes = 60, Price = 800, Description = "Tüy bakımı ve tıraş" };
        db.Services.AddRange(muayene, asi, kisirlastirma, dis, tiras);

        // Demo hekim ve üye parolaları depoda tutulmaz: User Secrets / ortam değişkeninden okunur
        // (Seed:VetPassword, Seed:MemberPassword). Tanımlı değilse rastgele üretilip konsola yazılır.
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");
        var vetPassword = config["Seed:VetPassword"];
        var memberPassword = config["Seed:MemberPassword"];

        var vetUser1 = await EnsureUserAsync(userManager, "ayse.vet@klinik.com", "Dr. Ayşe Yılmaz", vetPassword, Roles.Veteriner, logger);
        var vetUser2 = await EnsureUserAsync(userManager, "mehmet.vet@klinik.com", "Dr. Mehmet Kaya", vetPassword, Roles.Veteriner, logger);

        var vet1 = new Veterinarian
        {
            Clinic = clinic, FullName = "Dr. Ayşe Yılmaz", Specialties = "Küçük hayvan, Dermatoloji", UserId = vetUser1.Id
        };
        var vet2 = new Veterinarian
        {
            Clinic = clinic, FullName = "Dr. Mehmet Kaya", Specialties = "Cerrahi, Egzotik hayvan", UserId = vetUser2.Id
        };
        db.Veterinarians.AddRange(vet1, vet2);

        foreach (var s in new[] { muayene, asi, dis, tiras })
            vet1.VeterinarianServices.Add(new VeterinarianService { Service = s });
        foreach (var s in new[] { muayene, asi, kisirlastirma })
            vet2.VeterinarianServices.Add(new VeterinarianService { Service = s });

        // Müsaitlik: vet1 Pzt-Cum 09-17, vet2 Sal/Per/Cmt 10-16
        foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            vet1.Availabilities.Add(new VetAvailability { DayOfWeek = d, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0) });
        foreach (var d in new[] { DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday })
            vet2.Availabilities.Add(new VetAvailability { DayOfWeek = d, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(16, 0) });

        // Örnek üye + evcil hayvan + aşı kaydı
        var owner = await EnsureUserAsync(userManager, "uye@ornek.com", "Ali Veli", memberPassword, Roles.Uye, logger);
        var pamuk = new Pet
        {
            Owner = owner, Name = "Pamuk", Species = "Kedi", Breed = "Van Kedisi",
            BirthDate = DateTime.Today.AddYears(-2), WeightKg = 4.2
        };
        pamuk.Vaccinations.Add(new Vaccination
        {
            VaccineName = "Karma Aşı", DateGiven = DateTime.Today.AddMonths(-11), NextDueDate = DateTime.Today.AddMonths(1)
        });
        pamuk.Vaccinations.Add(new Vaccination
        {
            VaccineName = "Kuduz Aşısı", DateGiven = DateTime.Today.AddMonths(-6), NextDueDate = DateTime.Today.AddMonths(6)
        });
        db.Pets.Add(pamuk);

        await db.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> um, string email, string fullName, string? password, string role, ILogger? logger = null)
    {
        var user = await um.FindByEmailAsync(email);
        if (user != null) return user;

        if (string.IsNullOrEmpty(password))
        {
            // Büyük harf + küçük harf + rakam içeren rastgele parola (kodda sabit parola yok)
            password = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)) + "a1";
            logger?.LogWarning("{Email} için parola tanımlı değil, rastgele üretildi: {Password}  " +
                               "(sabit bir parola için: dotnet user-secrets set \"Seed:VetPassword\" / \"Seed:MemberPassword\")",
                email, password);
        }

        user = new ApplicationUser { UserName = email, Email = email, FullName = fullName, EmailConfirmed = true };
        var result = await um.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException("Kullanıcı oluşturulamadı: " + string.Join("; ", result.Errors.Select(e => e.Description)));

        await um.AddToRoleAsync(user, role);
        return user;
    }
}
