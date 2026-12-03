using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;

namespace PaperTrail.Controllers;

public class AccountController(TrackingDb db, TimeProvider clock) : Controller
{
    [HttpGet, AllowAnonymous] public IActionResult Login(string? returnUrl) => User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home") : View(new LoginInput { ReturnUrl=returnUrl });
    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if (!ModelState.IsValid) return View(input);
        using var tx=await db.Database.BeginTransactionAsync();
        var user=await db.Users.SingleOrDefaultAsync(u => u.EmpNo == input.EmpNo);
        var now=clock.GetUtcNow().UtcDateTime;
        var valid=user != null && user.IsActive && !(user.LockedUntil > now) && Encoding.UTF8.GetByteCount(input.Password) <= 72 && BCrypt.Net.BCrypt.Verify(input.Password, user.PasswordHash);
        if (!valid) {
            if (user is { IsActive:true } && !(user.LockedUntil > now)) {
                user.FailedCount++;
                if (user.FailedCount >= 5) { user.LockedUntil=now.AddMinutes(15); user.FailedCount=0; }
                await db.SaveChangesAsync();
            }
            await tx.CommitAsync();
            ModelState.AddModelError("", "帳號或密碼不正確，或帳號暫時無法登入。連續輸錯 5 次將鎖定 15 分鐘。");
            input.Password=""; ModelState.Remove(nameof(input.Password));
            return View(input);
        }
        user!.FailedCount=0; user.LockedUntil=null;
        await db.SaveChangesAsync(); await tx.CommitAsync();
        await SignIn(user);
        if (user.MustChangePassword) return RedirectToAction(nameof(ChangePassword));
        return Url.IsLocalUrl(input.ReturnUrl) ? LocalRedirect(input.ReturnUrl!) : RedirectToAction("Index", "Home");
    }
    [HttpGet, Authorize] public IActionResult ChangePassword() => View(new PasswordInput());
    [HttpPost, Authorize]
    public async Task<IActionResult> ChangePassword(PasswordInput input)
    {
        var u=(AppUser)HttpContext.Items["Actor"]!;
        if (!ModelState.IsValid) return View(input);
        if (Encoding.UTF8.GetByteCount(input.NewPassword) > 72) ModelState.AddModelError("", "新密碼以 UTF-8 計算不得超過 72 bytes，請縮短中文字數。");
        if (Encoding.UTF8.GetByteCount(input.CurrentPassword) > 72 || !BCrypt.Net.BCrypt.Verify(input.CurrentPassword,u.PasswordHash)) ModelState.AddModelError("", "目前密碼不正確。");
        if (input.NewPassword == input.CurrentPassword) ModelState.AddModelError("", "新密碼不可與原密碼相同。");
        if (!ModelState.IsValid) return View(input);
        u.PasswordHash=BCrypt.Net.BCrypt.HashPassword(input.NewPassword,12);
        u.MustChangePassword=false; u.SecurityStamp=Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(); await SignIn(u);
        TempData["Success"]="密碼已更新。";
        return RedirectToAction("Index","Home");
    }
    [HttpPost, Authorize] public async Task<IActionResult> Logout() { await HttpContext.SignOutAsync(); return RedirectToAction(nameof(Login)); }
    [HttpGet] public IActionResult Denied() { Response.StatusCode=403; return View(); }
    private Task SignIn(AppUser u) => HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier,u.EmpNo), new Claim(ClaimTypes.Name,u.Name), new Claim(ClaimTypes.Role,u.Role), new Claim("stamp",u.SecurityStamp) }, CookieAuthenticationDefaults.AuthenticationScheme)),
        new AuthenticationProperties { IsPersistent=true, ExpiresUtc=clock.GetUtcNow().AddHours(8), AllowRefresh=false });
}
