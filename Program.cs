using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Data;
using VeterinerKlinik.Models.Entities;

var builder = WebApplication.CreateBuilder(args);

// Veritabanı: SQLite (bağlantı dizesi appsettings.json içinde, parola içermez)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=veteriner.db";
builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(connectionString));

// ASP.NET Core Identity (üç rol: Admin, Veteriner, Uye)
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        // Ödev gereği admin şifresi "sau" olduğu için kurallar gevşetildi
        o.Password.RequiredLength = 3;
        o.Password.RequireDigit = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddErrorDescriber<TurkishIdentityErrorDescriber>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
});

builder.Services.AddControllersWithViews();

var app = builder.Build();

// Veritabanını oluştur / migration uygula ve başlangıç verilerini ekle
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(scope.ServiceProvider, app.Configuration);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Varsayılan kültür Türkçe: ondalık ayırıcı virgül (ör. 500,50)
app.UseRequestLocalization(new RequestLocalizationOptions()
    .SetDefaultCulture("tr-TR")
    .AddSupportedCultures("tr-TR")
    .AddSupportedUICultures("tr-TR"));

app.UseHttpsRedirection();

// MapStaticAssets yalnızca derleme anında var olan dosyaları sunar;
// çalışırken yüklenen evcil hayvan fotoğrafları (wwwroot/uploads) için gerekli
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
