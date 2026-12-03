using Microsoft.EntityFrameworkCore;
using PaperTrail.Models;

namespace PaperTrail.Data;

public static class DemoSeed
{
    // Fake accounts only. A local, ignored handoff file lets the owner retrieve the generated password.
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
        var password = "Pov!" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));
        var hash = BCrypt.Net.BCrypt.HashPassword(password, 12);
        var people = new[] { ("000","管理員","ADM",Roles.Admin), ("101","A","RCV",Roles.Reception),
            ("201","B","SEC1",Roles.Staff), ("202","C","SEC1",Roles.Staff), ("301","D（課長）","DIV",Roles.Staff),
            ("401","E","SEC2",Roles.Staff), ("402","F","SEC2",Roles.Staff), ("601","G（主任）","DIR",Roles.Staff),
            ("701","H（處長）","HEAD",Roles.Staff) };
        foreach (var (emp, name, unit, role) in people)
            db.Users.Add(new AppUser { EmpNo=emp, Name=name, UnitCode=unit, Role=role, PasswordHash=hash });
        await db.SaveChangesAsync();
        var folder = credentialsDirectory ?? Path.Combine(contentRoot, "App_Data");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "demo-login.txt"),
            $"僅供假資料展示，請勿放入正式環境或提交到 Git。\n測試帳號：000, 101, 201, 202, 301, 401, 402, 601, 701\n首次登入密碼：{password}\n每個帳號首次登入均須修改密碼。\n");
    }
}
