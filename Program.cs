using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VeterinerKlinik.Booking;
using VeterinerKlinik.Data;
using VeterinerKlinik.Mcp;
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

    // Web sayfalarında giriş/yetki hatası bir sayfaya yönlendirir; REST API istemcisi (Postman, MCP vb.)
    // ise sayfa değil durum kodu bekler: /api altında 401 (giriş yok) ve 403 (yetki yok) döner.
    o.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        else ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

// Randevu kuralları (boş saat, kayıt, iptal): web sayfaları ve REST API aynı servisi kullanır
builder.Services.AddScoped<BookingService>();

// MCP sunucusu (yapay zekâ asistanları için araçlar): /mcp ucunda, e-posta + parola (Basic) ile korunur.
// Araçlar kullanıcıyı HttpContext üzerinden bilir. Standart (oturumlu) kip kullanılır: MCP Inspector gibi
// istemciler el sıkışmadan sonra oturum numarasıyla devam eder. Her istek yine kimliğini kendisi taşır.
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, BasicAuthenticationHandler>(BasicAuthenticationHandler.SchemeName, null);
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = false)
    .WithTools<VeterinerTools>();

builder.Services.AddControllersWithViews()
    // API yanıtlarında durumlar sayı yerine okunur metin olur: "Onaylandi", "Monday"
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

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

// Giriş yapmamış istek 401 alır; çerez değil yalnızca Basic başlığı kabul edilir
app.MapMcp("/mcp").RequireAuthorization(p => p
    .AddAuthenticationSchemes(BasicAuthenticationHandler.SchemeName)
    .RequireAuthenticatedUser());

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
