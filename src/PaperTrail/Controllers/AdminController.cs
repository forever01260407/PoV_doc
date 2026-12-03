using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;

namespace PaperTrail.Controllers;

[Authorize(Roles=Roles.Admin)]
public class AdminController(TrackingDb db) : Controller
{
    public async Task<IActionResult> Index() => View(new AdminModel(await db.Users.Include(u => u.Unit).OrderBy(u => u.EmpNo).AsNoTracking().ToListAsync(),await db.Units.OrderBy(u => u.UnitCode).AsNoTracking().ToListAsync()));
    [HttpGet] public async Task<IActionResult> UserEdit(string? id) {
        ViewBag.Units=await db.Units.OrderBy(u => u.UnitCode).ToListAsync(); ViewBag.IsNew=id==null;
        if (id==null) return View(new UserInput());
        var u=await db.Users.FindAsync(id); if(u==null) return NotFound();
        return View(new UserInput { EmpNo=u.EmpNo, Name=u.Name, UnitCode=u.UnitCode, Role=u.Role, IsActive=u.IsActive });
    }
    [HttpPost] public async Task<IActionResult> UserEdit(UserInput input, bool isNew) {
        ViewBag.Units=await db.Units.OrderBy(u => u.UnitCode).ToListAsync(); ViewBag.IsNew=isNew;
        if (!new[] { Roles.Admin,Roles.Reception,Roles.Staff }.Contains(input.Role)) ModelState.AddModelError("Role","角色不正確。");
        if (!await db.Units.AnyAsync(u => u.UnitCode==input.UnitCode)) ModelState.AddModelError("UnitCode","請選擇單位。");
        if (int.TryParse(input.EmpNo,out var n) && n is >=500 and <=599) ModelState.AddModelError("EmpNo","500–599 為保留區段，不建立帳號。");
        if(!ModelState.IsValid) return View(input);
        var user=await db.Users.FindAsync(input.EmpNo);
        if(isNew && user!=null) { ModelState.AddModelError("EmpNo","員工編號已存在。"); return View(input); }
        if(!isNew && user==null) return NotFound();
        if(user?.Role==Roles.Admin && (!input.IsActive || input.Role!=Roles.Admin) && await db.Users.CountAsync(u => u.IsActive && u.Role==Roles.Admin)<=1) {
            ModelState.AddModelError("","必須保留至少一位有效管理員。"); return View(input);
        }
        if (input.Role==Roles.Admin && user?.Role!=Roles.Admin && await db.Documents.AnyAsync(d => d.HolderEmpNo==input.EmpNo && d.Status!=DocStates.Closed)) {
            ModelState.AddModelError("","此帳號仍持有未結案公文，請先完成交接再改為管理員。"); return View(input);
        }
        if (input.Role==Roles.Admin && await db.Handoffs.AnyAsync(h => h.ToEmpNo==input.EmpNo && h.Result==null)) {
            ModelState.AddModelError("","此帳號仍有待簽收公文，請先處理後再改為管理員。"); return View(input);
        }
        if (user==null) {
            var password=GeneratePassword();
            user=new AppUser { EmpNo=input.EmpNo, PasswordHash=BCrypt.Net.BCrypt.HashPassword(password,12) };
            db.Users.Add(user); TempData["GeneratedPassword"]=$"{input.EmpNo} 的首次登入密碼：{password}（此頁只顯示一次，請交給本人）";
        }
        user.Name=input.Name.Trim(); user.UnitCode=input.UnitCode; user.Role=input.Role; user.IsActive=input.IsActive;
        await db.SaveChangesAsync(); TempData["Success"]="帳號已儲存。歷史交接單位保持原紀錄。";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost] public async Task<IActionResult> ResetPassword(string empNo) {
        var user=await db.Users.FindAsync(empNo); if(user==null) return NotFound();
        var password=GeneratePassword();
        user.PasswordHash=BCrypt.Net.BCrypt.HashPassword(password,12); user.MustChangePassword=true;
        user.SecurityStamp=Guid.NewGuid().ToString("N"); user.FailedCount=0; user.LockedUntil=null;
        await db.SaveChangesAsync(); TempData["GeneratedPassword"]=$"{empNo} 的重設密碼：{password}（下次登入強制修改）";
        return RedirectToAction(nameof(Index));
    }
    [HttpPost] public async Task<IActionResult> SaveUnit(UnitInput input) {
        if (!ModelState.IsValid) { TempData["Error"]="單位格式不正確：代碼限 2–12 碼大寫英文或數字，名稱為必填。"; return RedirectToAction(nameof(Index)); }
        var unit=await db.Units.FindAsync(input.UnitCode);
        if (unit==null) { unit=new Unit { UnitCode=input.UnitCode }; db.Units.Add(unit); }
        unit.Name=input.Name.Trim(); unit.Room=input.Room.Trim(); await db.SaveChangesAsync();
        TempData["Success"]="單位已儲存。"; return RedirectToAction(nameof(Index));
    }
    private static string GeneratePassword() => "Temp!"+Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
}
