using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Mcp;

// MCP ucu (/mcp) için kimlik doğrulama. MCP istemcileri (Inspector, VS Code, Claude Desktop) çerez ya da
// giriş formu kullanamaz; her isteğe bir "Authorization" başlığı eklerler. Bu sınıf başlıktaki
// "Basic base64(e-posta:parola)" değerini okur ve parolayı sitenin kendi kullanıcı kayıtlarına (Identity)
// karşı doğrular. Böylece araçlar "kim çağırıyor" sorusunun cevabını ve rollerini bilir.
// Parola kodda ya da depoda tutulmaz; istemci yapılandırmasında girilir.
public class BasicAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Basic";

    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;

    public BasicAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
        UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn)
        : base(options, logger, encoder)
    {
        _users = users;
        _signIn = signIn;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Başlık yoksa ya da Basic değilse "kimlik yok" demektir; yetkilendirme 401 ile karşılık verir
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !SchemeName.Equals(header.Scheme, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(header.Parameter))
            return AuthenticateResult.NoResult();

        string email, password;
        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter));
            var colon = decoded.IndexOf(':');
            if (colon <= 0) return AuthenticateResult.Fail("Başlık 'e-posta:parola' biçiminde olmalıdır.");
            email = decoded[..colon];
            password = decoded[(colon + 1)..];
        }
        catch (FormatException)
        {
            return AuthenticateResult.Fail("Başlık geçerli bir base64 değeri değil.");
        }

        // Kullanıcı yok ve parola yanlış durumları aynı mesajı verir: hangisinin yanlış olduğu sezdirilmez
        var user = await _users.FindByEmailAsync(email);
        if (user == null)
            return AuthenticateResult.Fail("E-posta ya da parola hatalı.");

        // lockoutOnFailure: art arda yanlış denemelerde hesap geçici kilitlenir (parola deneme saldırısına karşı)
        var result = await _signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!result.Succeeded)
            return AuthenticateResult.Fail(result.IsLockedOut
                ? "Çok fazla hatalı deneme: hesap geçici olarak kilitlendi."
                : "E-posta ya da parola hatalı.");

        // Kimlik numarası (NameIdentifier) ve roller bu nesnede gelir; araçlar yetki kararını buna göre verir
        var principal = await _signIn.CreateUserPrincipalAsync(user);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    // Kimlik doğrulanamadığında tarayıcı/istemci hangi yöntemin beklendiğini bu başlıktan öğrenir
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Basic realm=\"VeterinerKlinik MCP\", charset=\"UTF-8\"";
        return Task.CompletedTask;
    }
}
