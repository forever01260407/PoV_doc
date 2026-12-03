using System.ComponentModel.DataAnnotations;

namespace PaperTrail.Models;

public class LoginInput
{
    [Required(ErrorMessage="請輸入員工編號"), RegularExpression(@"^\d{3}$", ErrorMessage="請輸入三碼員工編號")]
    public string EmpNo { get; set; } = "";
    [Required(ErrorMessage="請輸入密碼"), DataType(DataType.Password)] public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}
public class PasswordInput
{
    [Required(ErrorMessage="請輸入目前密碼"), DataType(DataType.Password)] public string CurrentPassword { get; set; } = "";
    [Required(ErrorMessage="請輸入新密碼"), StringLength(64, ErrorMessage="密碼上限 64 個字元"), DataType(DataType.Password)]
    public string NewPassword { get; set; } = "";
    [Compare(nameof(NewPassword), ErrorMessage="兩次新密碼不相同"), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}
public class CreateDocumentInput
{
    [StringLength(80)] public string RecvNo { get; set; } = "";
    [Required(ErrorMessage="請填寫主旨"), StringLength(300)] public string Subject { get; set; } = "";
    [StringLength(120)] public string SourceAgency { get; set; } = "";
    [DataType(DataType.Date)] public DateTime? DueDate { get; set; }
}
public class DocumentActionInput
{
    [Required] public string DocNo { get; set; } = "";
    [Required] public string RowVersion { get; set; } = "";
    public string? ToEmpNo { get; set; }
    [StringLength(500)] public string? Note { get; set; }
}
public class UserInput
{
    [Required, RegularExpression(@"^\d{3}$", ErrorMessage="員工編號須為三碼數字")] public string EmpNo { get; set; } = "";
    [Required, StringLength(60)] public string Name { get; set; } = "";
    [Required] public string UnitCode { get; set; } = "";
    [Required] public string Role { get; set; } = Roles.Staff;
    public bool IsActive { get; set; } = true;
}
public class UnitInput
{
    [Required, RegularExpression(@"^[A-Z0-9]{2,12}$", ErrorMessage="代碼須為 2–12 碼大寫英文或數字")] public string UnitCode { get; set; } = "";
    [Required, StringLength(60)] public string Name { get; set; } = "";
    [StringLength(20)] public string Room { get; set; } = "";
}
public record DashboardModel(List<Document> Documents, int HeldCount, int InboxCount, int OutboxCount, string Tab, string? Query, AppUser Actor, int PendingTotal, Document? OldestOpen);
public record DetailModel(Document Document, List<AppUser> Recipients, AppUser Actor);
public record AdminModel(List<AppUser> Users, List<Unit> Units);

public static class Display
{
    public static DateTime Taipei(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc).AddHours(8);
    public static string Time(DateTime value) => Taipei(value).ToString("yyyy/MM/dd HH:mm:ss");
    public static string Duration(TimeSpan span)
    {
        if (span.TotalSeconds < 0) return "—";
        if (span.TotalMinutes < 1) return $"{(int)span.TotalSeconds} 秒";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} 分";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} 小時 {span.Minutes} 分";
        return $"{(int)span.TotalDays} 天 {span.Hours} 小時";
    }
}
