using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;
using PaperTrail.Services;
using QRCoder;

namespace PaperTrail.Controllers;

[Authorize]
public class DocumentsController(TrackingDb db, DocumentService workflow) : Controller
{
    private AppUser Actor => (AppUser)HttpContext.Items["Actor"]!;
    [HttpGet, Authorize(Roles=Roles.Reception)] public IActionResult Create() => View(new CreateDocumentInput());
    [HttpPost, Authorize(Roles=Roles.Reception)]
    public async Task<IActionResult> Create(CreateDocumentInput input)
    {
        if (!ModelState.IsValid) return View(input);
        try { var d=await workflow.Create(Actor,input); TempData["Success"]="公文已建檔，可列印 QR 標籤。"; return RedirectToAction(nameof(Details),new { id=d.DocNo }); }
        catch (Exception e) when (e is WorkflowException or DbUpdateException or SqliteException) { ModelState.AddModelError("",e is WorkflowException ? e.Message : "資料正在更新，請稍後重試。"); return View(input); }
    }
    public async Task<IActionResult> Details(string id)
    {
        var d=await workflow.VisibleTo(Actor).Include(x => x.Holder).ThenInclude(x => x.Unit).Include(x => x.Events).Include(x => x.Handoffs).AsNoTracking().SingleOrDefaultAsync(x => x.DocNo==id);
        if (d==null) return NotFound("找不到公文，或您沒有查閱權限。");
        var recipients=await db.Users.Include(u => u.Unit).Where(u => u.IsActive && u.Role!=Roles.Admin && u.EmpNo!=d.HolderEmpNo).OrderBy(u => u.EmpNo).AsNoTracking().ToListAsync();
        return View(new DetailModel(d,recipients,Actor));
    }
    [HttpPost]
    public async Task<IActionResult> Act(string operation, DocumentActionInput input)
    {
        if (!ModelState.IsValid) { TempData["Error"]="輸入不完整或備註過長，請重新操作。"; return RedirectToAction(nameof(Details),new { id=input.DocNo }); }
        try {
            await workflow.Apply(Actor,operation,input);
            TempData["Success"]=Actions.Label(operation)+"完成。";
            if (operation is "PRINT" or "REPRINT") return RedirectToAction(nameof(Label),new { id=input.DocNo });
        } catch (WorkflowException e) { TempData["Error"]=e.Message; }
        catch (Exception e) when (e is DbUpdateConcurrencyException or DbUpdateException or SqliteException) { TempData["Error"]="公文狀態已變更或資料忙碌，請重新整理後再試。"; }
        return RedirectToAction(nameof(Details),new { id=input.DocNo });
    }
    [HttpGet, Authorize(Roles=Roles.Reception+","+Roles.Admin)]
    public async Task<IActionResult> Label(string id)
    {
        var d=await db.Documents.AsNoTracking().SingleOrDefaultAsync(x => x.DocNo==id);
        if(d==null) return NotFound();
        return View(d);
    }
    [HttpGet, Authorize(Roles=Roles.Reception+","+Roles.Admin)]
    public async Task<IActionResult> Qr(string id)
    {
        if (!await db.Documents.AnyAsync(d => d.DocNo==id)) return NotFound();
        using var data=QRCodeGenerator.GenerateQrCode(id,QRCodeGenerator.ECCLevel.Q);
        using var png=new PngByteQRCode(data);
        return File(png.GetGraphic(8),"image/png");
    }
}
