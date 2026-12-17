using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VeterinerKlinik.Api;
using VeterinerKlinik.Models.Entities;

namespace VeterinerKlinik.Controllers.Api;

// API için JSON ile giriş: Postman/curl gibi istemciler web formundaki güvenlik belirtecini (antiforgery)
// almadan giriş yapabilsin diye. Başarılı girişte oturum çerezi döner; sonraki isteklerde istemci bu çerezi gönderir.
[ApiController]
[Route("api/auth")]
public class AuthApiController : ControllerBase
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public AuthApiController(SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> userManager)
    {
        _signInManager = signInManager;
        _userManager = userManager;
    }

    // Yalnızca JSON kabul edilir: başka bir sitedeki form, tarayıcıdan bu adrese istek gönderemez
    [HttpPost("login"), Consumes("application/json")]
    public async Task<ActionResult<UserDto>> Login(LoginRequest request)
    {
        var result = await _signInManager.PasswordSignInAsync(
            request.Email, request.Password, isPersistent: false, lockoutOnFailure: false);
        if (!result.Succeeded)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "E-posta veya şifre hatalı.");

        var user = (await _userManager.FindByEmailAsync(request.Email))!;
        return new UserDto(user.Id, user.Email!, user.FullName, (await _userManager.GetRolesAsync(user)).ToList());
    }

    // Giriş yapan kullanıcının kim olduğunu ve rollerini söyler
    [HttpGet("me"), Authorize]
    public async Task<ActionResult<UserDto>> Me()
    {
        var user = (await _userManager.GetUserAsync(User))!;
        return new UserDto(user.Id, user.Email!, user.FullName, (await _userManager.GetRolesAsync(user)).ToList());
    }
}
