using System.ComponentModel.DataAnnotations;

namespace PaperTrail.Models;

public static class Roles
{
    public const string Admin = "Admin", Reception = "Reception", Staff = "Staff";
    public static string Label(string role) => role switch { Admin => "管理員", Reception => "收發人員", _ => "一般同仁" };
}
public static class DocStates
{
    public const string Held = "HELD", Pending = "PENDING", Closed = "CLOSED";
    public static string Label(string state) => state switch { Held => "持有中", Pending => "待簽收", Closed => "已結案", _ => state };
}
public static class Actions
{
    public static string Label(string action) => action switch {
        "CREATE" => "建檔", "SEND" => "送件", "ACCEPT" => "簽收", "REJECT" => "拒收",
        "RECALL" => "撤回", "CLOSE" => "結案", "PRINT" => "列印標籤", "REPRINT" => "補印標籤", "ADMIN_FIX" => "管理員更正持有人", _ => action
    };
}
public class Unit
{
    [Key, MaxLength(12)] public string UnitCode { get; set; } = "";
    [MaxLength(60)] public string Name { get; set; } = "";
    [MaxLength(20)] public string Room { get; set; } = "";
}
public class AppUser
{
    [Key, MaxLength(3)] public string EmpNo { get; set; } = "";
    [MaxLength(60)] public string Name { get; set; } = "";
    public string UnitCode { get; set; } = "";
    public Unit Unit { get; set; } = null!;
    public string Role { get; set; } = Roles.Staff;
    public string PasswordHash { get; set; } = "";
    public bool MustChangePassword { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public int FailedCount { get; set; }
    public DateTime? LockedUntil { get; set; }
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
}
public class Document
{
    [Key, MaxLength(32)] public string DocNo { get; set; } = "";
    [MaxLength(80)] public string RecvNo { get; set; } = "";
    [MaxLength(300)] public string Subject { get; set; } = "";
    [MaxLength(120)] public string SourceAgency { get; set; } = "";
    public string Status { get; set; } = DocStates.Held;
    public string HolderEmpNo { get; set; } = "";
    public AppUser Holder { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? ClosedAt { get; set; }
    [ConcurrencyCheck] public string RowVersion { get; set; } = Guid.NewGuid().ToString("N");
    public List<Handoff> Handoffs { get; set; } = [];
    public List<DocumentEvent> Events { get; set; } = [];
}
public class Handoff
{
    public long Id { get; set; }
    public string DocNo { get; set; } = "";
    public Document Document { get; set; } = null!;
    public string FromEmpNo { get; set; } = "";
    public string ToEmpNo { get; set; } = "";
    public string FromName { get; set; } = "";
    public string ToName { get; set; } = "";
    public string FromUnit { get; set; } = "";
    public string ToUnit { get; set; } = "";
    public DateTime SentAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? Result { get; set; }
    [MaxLength(500)] public string Note { get; set; } = "";
}
public class DocumentEvent
{
    public long Id { get; set; }
    public string DocNo { get; set; } = "";
    public Document Document { get; set; } = null!;
    public string Action { get; set; } = "";
    public string ByEmpNo { get; set; } = "";
    public string ByName { get; set; } = "";
    public string ByUnit { get; set; } = "";
    public DateTime At { get; set; }
    [MaxLength(700)] public string Note { get; set; } = "";
}
public class DocNoSequence
{
    [Key] public int Year { get; set; }
    public int LastNo { get; set; }
}
