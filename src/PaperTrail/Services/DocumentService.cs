using System.Data;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;

namespace PaperTrail.Services;

public class WorkflowException(string message) : Exception(message);

public class DocumentService(TrackingDb db, TimeProvider clock)
{
    public IQueryable<Document> VisibleTo(AppUser actor) => actor.Role != Roles.Staff ? db.Documents :
        db.Documents.Where(d => d.HolderEmpNo == actor.EmpNo || d.Events.Any(e => e.ByEmpNo == actor.EmpNo) ||
            d.Handoffs.Any(h => h.FromEmpNo == actor.EmpNo || (h.ToEmpNo == actor.EmpNo && (h.Result == null || h.Result == "ACCEPTED" || h.Result == "REJECTED"))));

    public async Task<Document> Create(AppUser actor, CreateDocumentInput input)
    {
        Require(actor.IsActive && actor.Role is Roles.Reception or Roles.Staff, "只有一般同仁或收發人員可以建立公文。");
        Require(!string.IsNullOrWhiteSpace(input.Subject), "請填寫主旨。");
        using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var now = clock.GetUtcNow().UtcDateTime;
        var year = Display.Taipei(now).Year;
        var sequence = await db.DocNoSequence.FindAsync(year);
        if (sequence == null) { sequence = new DocNoSequence { Year=year }; db.DocNoSequence.Add(sequence); }
        sequence.LastNo++;
        var doc = new Document { DocNo=$"DOC-{year}-{sequence.LastNo:D4}", Subject=input.Subject.Trim(),
            RecvNo=input.RecvNo.Trim(), SourceAgency=input.SourceAgency.Trim(), DueDate=input.DueDate,
            HolderEmpNo=actor.EmpNo, CreatedAt=now };
        db.Documents.Add(doc);
        Event(doc, actor, "CREATE", "建立公文", now);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return doc;
    }

    public async Task Apply(AppUser actor, string action, DocumentActionInput input)
    {
        using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var d = await db.Documents.Include(x => x.Handoffs).SingleOrDefaultAsync(x => x.DocNo == input.DocNo);
        Require(d != null, "找不到公文。");
        Require(actor.IsActive, "帳號已停用。");
        Require(d!.RowVersion == input.RowVersion, "公文狀態已變更，請重新整理。");
        var pending = d.Handoffs.SingleOrDefault(h => h.Result == null);
        var now = clock.GetUtcNow().UtcDateTime;
        var note = input.Note?.Trim() ?? "";
        Require(note.Length <= 500, "備註不可超過 500 字。");
        switch (action)
        {
            case "SEND":
                Require(actor.Role != Roles.Admin && d.HolderEmpNo == actor.EmpNo && d.Status == DocStates.Held && pending == null, "只有目前持有人可以送出持有中的公文。");
                var recipient = await db.Users.Include(u => u.Unit).SingleOrDefaultAsync(u => u.EmpNo == input.ToEmpNo && u.IsActive);
                Require(recipient != null && recipient.EmpNo != actor.EmpNo && recipient.Role != Roles.Admin, "請選擇其他有效的收件人。");
                d.Handoffs.Add(new Handoff { DocNo=d.DocNo, FromEmpNo=actor.EmpNo, ToEmpNo=recipient!.EmpNo,
                    FromName=actor.Name, ToName=recipient.Name, FromUnit=actor.Unit.Name, ToUnit=recipient.Unit.Name, SentAt=now, Note=note });
                d.Status = DocStates.Pending;
                note = $"送給 {recipient.EmpNo} {recipient.Name}（{recipient.Unit.Name}）" + Suffix(note);
                break;
            case "ACCEPT":
            case "REJECT":
            case "RECALL":
                Require(actor.Role != Roles.Admin && d.Status == DocStates.Pending && pending != null, "這份公文目前沒有待簽收的交接。");
                Require(action == "RECALL" ? pending!.FromEmpNo == actor.EmpNo : pending!.ToEmpNo == actor.EmpNo, "您沒有這個交接動作的權限。");
                if (action == "REJECT") Require(!string.IsNullOrWhiteSpace(note), "拒收時請填寫原因。");
                pending!.ResolvedAt = now;
                pending.Result = action switch { "ACCEPT" => "ACCEPTED", "REJECT" => "REJECTED", _ => "RECALLED" };
                if (note.Length > 0) pending.Note = note;
                d.Status = DocStates.Held;
                if (action == "ACCEPT") d.HolderEmpNo = actor.EmpNo;
                break;
            case "CLOSE":
                Require(actor.Role != Roles.Admin && d.HolderEmpNo == actor.EmpNo && d.Status == DocStates.Held && pending == null, "只有目前持有人可以結案，待簽收時不能結案。");
                d.Status = DocStates.Closed;
                d.ClosedAt = now;
                break;
            case "PRINT":
            case "REPRINT":
                Require(await VisibleTo(actor).AnyAsync(x => x.DocNo == d.DocNo), "您沒有這份公文的列印權限。");
                if (action=="PRINT" && await db.DocumentEvents.AnyAsync(e=>e.DocNo==d.DocNo && (e.Action=="PRINT" || e.Action=="REPRINT"))) action="REPRINT";
                note = Actions.Label(action) + Suffix(note);
                break;
            case "ADMIN_FIX":
                Require(actor.Role == Roles.Admin && d.Status != DocStates.Closed, "只有管理員可以更正未結案公文的持有人。");
                Require(note.Length > 0, "例外更正必須填寫原因。");
                var holder = await db.Users.Include(u => u.Unit).SingleOrDefaultAsync(u => u.EmpNo == input.ToEmpNo && u.IsActive && u.Role != Roles.Admin);
                Require(holder != null && holder.EmpNo != d.HolderEmpNo, "請選擇不同的有效持有人。");
                if (pending != null) { pending.Result="RECALLED"; pending.ResolvedAt=now; pending.Note="管理員更正持有人，取消待簽收交接：" + note; }
                note = $"持有人由 {d.HolderEmpNo} 更正為 {holder!.EmpNo} {holder.Name}（{holder.Unit.Name}）；原因：{note}";
                d.HolderEmpNo=holder.EmpNo;
                d.Status=DocStates.Held;
                break;
            default: throw new WorkflowException("不支援的操作。");
        }
        d.RowVersion = Guid.NewGuid().ToString("N");
        Event(d, actor, action, note, now);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    private void Event(Document d, AppUser actor, string action, string note, DateTime at) => d.Events.Add(new DocumentEvent {
        DocNo=d.DocNo, Action=action, ByEmpNo=actor.EmpNo, ByName=actor.Name, ByUnit=actor.Unit.Name, At=at, Note=note });
    private static string Suffix(string note) => note.Length == 0 ? "" : "；" + note;
    private static void Require(bool condition, string message) { if (!condition) throw new WorkflowException(message); }
}
