using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;
using PaperTrail.Services;

namespace PaperTrail.Controllers;

[Authorize]
public class HomeController(TrackingDb db, DocumentService workflow) : Controller
{
    public async Task<IActionResult> Index(string tab="mine", string? q=null)
    {
        var actor=(AppUser)HttpContext.Items["Actor"]!;
        if(actor.Role==Roles.Admin && tab=="mine") tab="all";
        var pendingTotal=actor.Role==Roles.Staff ? 0 : await db.Documents.CountAsync(d=>d.Status==DocStates.Pending);
        var oldestOpen=actor.Role==Roles.Staff ? null : await db.Documents.Where(d=>d.Status!=DocStates.Closed).OrderBy(d=>d.CreatedAt).AsNoTracking().FirstOrDefaultAsync();
        var visible=workflow.VisibleTo(actor);
        var held=await db.Documents.CountAsync(d => d.HolderEmpNo==actor.EmpNo && d.Status==DocStates.Held);
        var inbox=await db.Handoffs.CountAsync(h => h.ToEmpNo==actor.EmpNo && h.Result==null);
        var outbox=await db.Handoffs.CountAsync(h => h.FromEmpNo==actor.EmpNo && h.Result==null);
        if (!string.IsNullOrWhiteSpace(q)) {
            q=q.Trim();
            var exact=await visible.SingleOrDefaultAsync(d => d.DocNo==q);
            if(exact != null) return RedirectToAction("Details","Documents",new { id=exact.DocNo });
            visible=visible.Where(d => d.DocNo.Contains(q) || d.Subject.Contains(q) || d.RecvNo.Contains(q));
            tab="search";
        } else visible=tab switch {
            "inbox" => visible.Where(d => d.Handoffs.Any(h => h.ToEmpNo==actor.EmpNo && h.Result==null)),
            "outbox" => visible.Where(d => d.Handoffs.Any(h => h.FromEmpNo==actor.EmpNo && h.Result==null)),
            "all" => visible,
            _ => visible.Where(d => d.HolderEmpNo==actor.EmpNo && d.Status!=DocStates.Closed)
        };
        var docs=await visible.Include(d => d.Holder).ThenInclude(u => u.Unit).Include(d => d.Handoffs).OrderByDescending(d => d.CreatedAt).Take(100).AsNoTracking().ToListAsync();
        return View(new DashboardModel(docs,held,inbox,outbox,tab,q,actor,pendingTotal,oldestOpen));
    }
    public IActionResult Scan() => View();
    [AllowAnonymous] public IActionResult Error() { Response.StatusCode=500; return View(); }
}
