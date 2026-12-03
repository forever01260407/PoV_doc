using Microsoft.EntityFrameworkCore;
using PaperTrail.Models;

namespace PaperTrail.Data;

public static class DemoSeed
{
    // Demonstration defaults: employee number is the password; no mandatory password change.
    public static async Task Initialize(TrackingDb db, string contentRoot, bool demo, string? credentialsDirectory=null)
    {
        await db.Database.EnsureCreatedAsync();
        if (!demo || await db.Users.AnyAsync()) return;
        var units = new[] {
            new Unit { UnitCode="ADM", Name="系統管理" }, new Unit { UnitCode="RCV", Name="收發室", Room="501" },
            new Unit { UnitCode="SEC1", Name="第一承辦組", Room="502" }, new Unit { UnitCode="DIV", Name="課長室", Room="503" },
            new Unit { UnitCode="SEC2", Name="第二承辦組", Room="504" }, new Unit { UnitCode="DIR", Name="主任室", Room="505" },
            new Unit { UnitCode="HEAD", Name="處長室", Room="506" }
        };
        db.Units.AddRange(units);
        var people = new[] { ("000","管理員","ADM",Roles.Admin), ("101","A","RCV",Roles.Reception),
            ("201","B","SEC1",Roles.Staff), ("202","C","SEC1",Roles.Staff), ("301","D（課長）","DIV",Roles.Staff),
            ("401","E","SEC2",Roles.Staff), ("402","F","SEC2",Roles.Staff), ("601","G（主任）","DIR",Roles.Staff),
            ("701","H（處長）","HEAD",Roles.Staff) };
        foreach (var (emp, name, unit, role) in people)
            db.Users.Add(new AppUser { EmpNo=emp, Name=name, UnitCode=unit, Role=role, PasswordHash=BCrypt.Net.BCrypt.HashPassword(emp,12), MustChangePassword=false });
        await db.SaveChangesAsync();
        var folder = credentialsDirectory ?? Path.Combine(contentRoot, "App_Data");
        await WriteCredentials(db,folder);
    }

    public static async Task ResetPasswords(TrackingDb db, string folder)
    {
        foreach(var user in await db.Users.ToListAsync()) {
            user.PasswordHash=BCrypt.Net.BCrypt.HashPassword(user.EmpNo,12);
            user.MustChangePassword=false;
            user.FailedCount=0; user.LockedUntil=null;
            user.SecurityStamp=Guid.NewGuid().ToString("N");
        }
        await db.SaveChangesAsync();
        await WriteCredentials(db,folder);
    }

    private static async Task WriteCredentials(TrackingDb db, string folder)
    {
        Directory.CreateDirectory(folder);
        var accounts=await db.Users.OrderBy(u=>u.EmpNo).Select(u=>u.EmpNo).ToListAsync();
        await File.WriteAllTextAsync(Path.Combine(folder, "demo-login.txt"),
            "展示帳號的預設密碼與帳號相同，不需要更改密碼。\n" + string.Join("\n", accounts.Select(emp=>$"帳號：{emp}　密碼：{emp}")) + "\n");
    }
}
