using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;
using PaperTrail.Services;
using Xunit;

namespace PaperTrail.Tests;

public class WorkflowTests : IDisposable
{
    private readonly string path=Path.Combine(Path.GetTempPath(),"papertrail-test-"+Guid.NewGuid()+".db");
    private readonly TrackingDb db;
    private readonly TestClock clock=new();
    private readonly DocumentService service;
    public WorkflowTests()
    {
        db=new TrackingDb(new DbContextOptionsBuilder<TrackingDb>().UseSqlite($"Data Source={path};Pooling=False").Options);
        db.Database.EnsureCreated();
        TestPeople.Seed(db);
        service=new DocumentService(db,clock);
    }
    private AppUser User(string emp)=>db.Users.Include(u=>u.Unit).Single(u=>u.EmpNo==emp);
    private Task<Document> Create()=>service.Create(User("101"),new CreateDocumentInput { Subject="測試公文", RecvNo="假收文001" });
    private Task Act(Document d,string actor,string action,string? to=null,string? note=null,string? version=null)=>service.Apply(User(actor),action,new DocumentActionInput { DocNo=d.DocNo,RowVersion=version??d.RowVersion,ToEmpNo=to,Note=note });

    [Theory] [InlineData("201")] [InlineData("202")]
    public async Task StaffCanCreatePrintAndInitiateHandoff(string employee)
    {
        var creator=User(employee);
        var d=await service.Create(creator,new CreateDocumentInput { Subject="一般同仁主動送件" });
        Assert.Equal(employee,d.HolderEmpNo);
        await Act(d,employee,"PRINT");
        await Act(d,employee,"SEND","101");
        Assert.Equal(employee,d.HolderEmpNo); Assert.Equal(DocStates.Pending,d.Status);
        await Act(d,"101","ACCEPT");
        Assert.Equal("101",d.HolderEmpNo);
        var evt=await db.DocumentEvents.SingleAsync(e=>e.DocNo==d.DocNo && e.Action=="CREATE");
        Assert.Equal(employee,evt.ByEmpNo); Assert.Equal(creator.Unit.Name,evt.ByUnit);
    }
    [Fact] public async Task AdminCannotInitiateDocuments()
    {
        await Assert.ThrowsAsync<WorkflowException>(()=>service.Create(User("000"),new CreateDocumentInput { Subject="管理員不可建立" }));
    }

    [Fact] public async Task EndToEnd_HolderChangesOnlyOnAcceptance_ThenCloses()
    {
        var d=await Create();
        clock.Advance(TimeSpan.FromMinutes(5));
        await Act(d,"101","SEND","201");
        Assert.Equal(DocStates.Pending,d.Status); Assert.Equal("101",d.HolderEmpNo);
        clock.Advance(TimeSpan.FromMinutes(2));
        await Act(d,"201","ACCEPT");
        Assert.Equal("201",d.HolderEmpNo); Assert.Equal(DocStates.Held,d.Status);
        clock.Advance(TimeSpan.FromMinutes(3));
        await Act(d,"201","CLOSE");
        Assert.Equal(DocStates.Closed,d.Status); Assert.NotNull(d.ClosedAt);
        Assert.Equal(new[] { "CREATE","SEND","ACCEPT","CLOSE" },db.DocumentEvents.OrderBy(e=>e.Id).Select(e=>e.Action));
        var h=await db.Handoffs.SingleAsync(); Assert.Equal(TimeSpan.FromMinutes(2),h.ResolvedAt-h.SentAt);
    }
    [Fact] public async Task RejectRequiresReason_AndKeepsOriginalHolder()
    {
        var d=await Create(); await Act(d,"101","SEND","201");
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"201","REJECT"));
        await Act(d,"201","REJECT",note:"送錯單位");
        Assert.Equal("101",d.HolderEmpNo); Assert.Equal(DocStates.Held,d.Status);
        Assert.Equal("REJECTED",(await db.Handoffs.SingleAsync()).Result);
    }
    [Fact] public async Task RecallCancelsPending_AndAllowsAnotherSend()
    {
        var d=await Create(); await Act(d,"101","SEND","201"); await Act(d,"101","RECALL");
        Assert.Equal("101",d.HolderEmpNo);
        await Act(d,"101","SEND","202");
        Assert.Equal(1,await db.Handoffs.CountAsync(h=>h.Result==null));
        Assert.Equal(2,await db.Handoffs.CountAsync());
    }
    [Theory] [InlineData("202","ACCEPT")] [InlineData("202","REJECT")] [InlineData("201","RECALL")]
    [InlineData("000","ACCEPT")] [InlineData("000","CLOSE")]
    public async Task OtherPeopleCannotResolveHandoff(string actor,string action)
    {
        var d=await Create(); await Act(d,"101","SEND","201");
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,actor,action,note:"測試"));
        Assert.Equal("101",d.HolderEmpNo); Assert.Equal(DocStates.Pending,d.Status);
    }
    [Fact] public async Task StaleVersionRejectsReplay_WithoutDuplicateEvent()
    {
        var d=await Create(); var oldVersion=d.RowVersion;
        await Act(d,"101","SEND","201");
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"101","SEND","202",version:oldVersion));
        Assert.Single(await db.Handoffs.ToListAsync()); Assert.Equal(2,await db.DocumentEvents.CountAsync());
    }
    [Fact] public async Task ConcurrentAcceptAndRecall_OnlyOneWins()
    {
        var d=await Create(); await Act(d,"101","SEND","201"); var version=d.RowVersion;
        async Task<bool> Attempt(string actor,string action) {
            await using var other=new TrackingDb(new DbContextOptionsBuilder<TrackingDb>().UseSqlite($"Data Source={path};Pooling=False;Default Timeout=15").Options);
            var u=await other.Users.Include(u=>u.Unit).SingleAsync(u=>u.EmpNo==actor);
            try { await new DocumentService(other,clock).Apply(u,action,new DocumentActionInput { DocNo=d.DocNo,RowVersion=version }); return true; }
            catch(WorkflowException) { return false; }
        }
        var results=await Task.WhenAll(Task.Run(()=>Attempt("201","ACCEPT")),Task.Run(()=>Attempt("101","RECALL")));
        Assert.Single(results,r=>r);
        db.ChangeTracker.Clear(); Assert.Equal(0,await db.Handoffs.CountAsync(h=>h.Result==null));
        Assert.Equal(3,await db.DocumentEvents.CountAsync());
    }
    [Fact] public async Task DatabaseEnforcesAtMostOnePendingHandoff()
    {
        var d=await Create(); await Act(d,"101","SEND","201");
        db.Handoffs.Add(new Handoff { DocNo=d.DocNo,FromEmpNo="101",ToEmpNo="202",SentAt=clock.GetUtcNow().UtcDateTime });
        await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
    }
    [Fact] public async Task SelfInactiveAndAdminRecipientsAreRejected()
    {
        var d=await Create();
        User("202").IsActive=false; await db.SaveChangesAsync();
        foreach(var target in new[]{"101","000","202","999"})
            await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"101","SEND",target));
        Assert.Equal(0,await db.Handoffs.CountAsync());
    }
    [Fact] public async Task ClosedDocumentsCannotBeSentOrReassigned()
    {
        var d=await Create(); await Act(d,"101","CLOSE");
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"101","SEND","201"));
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"000","ADMIN_FIX","201","離職"));
    }
    [Fact] public async Task AdminFixCancelsPendingAndRecordsReason()
    {
        var d=await Create(); await Act(d,"101","SEND","201");
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"000","ADMIN_FIX","202"));
        await Act(d,"000","ADMIN_FIX","202","原持有人離職");
        Assert.Equal("202",d.HolderEmpNo); Assert.Equal(DocStates.Held,d.Status);
        Assert.Equal("RECALLED",(await db.Handoffs.SingleAsync()).Result);
        Assert.Contains("原持有人離職",(await db.DocumentEvents.SingleAsync(e=>e.Action=="ADMIN_FIX")).Note);
    }
    [Fact] public async Task HistoryKeepsUnitSnapshot_WhenEmployeeChangesUnit()
    {
        var d=await Create(); await Act(d,"101","SEND","201");
        var b=User("201"); b.UnitCode="SEC2"; await db.SaveChangesAsync();
        Assert.Equal("第一承辦組",(await db.Handoffs.SingleAsync()).ToUnit);
        Assert.Equal("收發室",(await db.DocumentEvents.SingleAsync(e=>e.Action=="CREATE")).ByUnit);
    }
    [Fact] public async Task StaffVisibilityIncludesIncomingAndHandled_ButNotUnrelatedOrRecalled()
    {
        var d=await Create(); Assert.Empty(await service.VisibleTo(User("201")).ToListAsync());
        await Act(d,"101","SEND","201"); Assert.Single(await service.VisibleTo(User("201")).ToListAsync());
        Assert.Empty(await service.VisibleTo(User("202")).ToListAsync());
        await Act(d,"101","RECALL"); Assert.Empty(await service.VisibleTo(User("201")).ToListAsync());
        await Act(d,"101","SEND","201"); await Act(d,"201","ACCEPT"); await Act(d,"201","SEND","202"); await Act(d,"202","ACCEPT");
        Assert.Single(await service.VisibleTo(User("201")).ToListAsync());
    }
    [Fact] public async Task SequenceResetsByTaipeiYear_AndDoesNotDuplicate()
    {
        clock.Now=new DateTimeOffset(2026,12,31,15,59,0,TimeSpan.Zero);
        Assert.Equal("DOC-2026-0001",(await Create()).DocNo); Assert.Equal("DOC-2026-0002",(await Create()).DocNo);
        clock.Advance(TimeSpan.FromMinutes(2)); Assert.Equal("DOC-2027-0001",(await Create()).DocNo);
    }
    [Fact] public async Task RepeatedPrintRequestsAreAuditedAsReprints()
    {
        var d=await Create(); await Act(d,"101","PRINT"); await Act(d,"101","PRINT");
        Assert.Equal(new[]{"CREATE","PRINT","REPRINT"},await db.DocumentEvents.OrderBy(e=>e.Id).Select(e=>e.Action).ToArrayAsync());
        await Assert.ThrowsAsync<WorkflowException>(()=>Act(d,"201","REPRINT"));
    }
    [Fact] public async Task NativeSqliteIsNotTheVulnerableBundledVersion()
    {
        var connection=db.Database.GetDbConnection(); await connection.OpenAsync();
        await using var command=connection.CreateCommand(); command.CommandText="select sqlite_version()";
        Assert.True(Version.Parse((string)(await command.ExecuteScalarAsync())!)>=new Version(3,50,2));
    }
    [Fact] public async Task ResetDemoPasswordsPreservesDocumentsAndHistory()
    {
        var d=await Create(); await Act(d,"101","SEND","201");
        var stamp=User("201").SecurityStamp;
        User("201").MustChangePassword=true; User("201").LockedUntil=DateTime.UtcNow.AddHours(1); User("202").IsActive=false;
        await db.SaveChangesAsync();
        var folder=path+"-credentials";
        try {
            await DemoSeed.ResetPasswords(db,folder);
            Assert.Equal(1,await db.Documents.CountAsync()); Assert.Equal(1,await db.Handoffs.CountAsync()); Assert.Equal(2,await db.DocumentEvents.CountAsync());
            foreach(var user in await db.Users.ToListAsync()) { Assert.True(BCrypt.Net.BCrypt.Verify(user.EmpNo,user.PasswordHash)); Assert.False(user.MustChangePassword); Assert.Null(user.LockedUntil); }
            Assert.NotEqual(stamp,User("201").SecurityStamp); Assert.False(User("202").IsActive);
        } finally { if(File.Exists(Path.Combine(folder,"demo-login.txt"))) File.Delete(Path.Combine(folder,"demo-login.txt")); if(Directory.Exists(folder)) Directory.Delete(folder); }
    }
    [Fact] public async Task NewDemoDatabaseHasNineDirectLoginAccounts()
    {
        var freshPath=path+"-fresh"; var folder=path+"-new-credentials";
        try {
            await using var fresh=new TrackingDb(new DbContextOptionsBuilder<TrackingDb>().UseSqlite($"Data Source={freshPath};Pooling=False").Options);
            await DemoSeed.Initialize(fresh,folder,true,folder);
            var users=await fresh.Users.ToListAsync(); Assert.Equal(9,users.Count);
            foreach(var user in users) { Assert.True(BCrypt.Net.BCrypt.Verify(user.EmpNo,user.PasswordHash)); Assert.False(user.MustChangePassword); }
        } finally { if(File.Exists(freshPath)) File.Delete(freshPath); if(File.Exists(Path.Combine(folder,"demo-login.txt"))) File.Delete(Path.Combine(folder,"demo-login.txt")); if(Directory.Exists(folder)) Directory.Delete(folder); }
    }
    public void Dispose() { db.Dispose(); if(File.Exists(path)) File.Delete(path); }
}

public class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; }=new(2026,12,3,10,0,0,TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow()=>Now;
    public void Advance(TimeSpan interval)=>Now=Now.Add(interval);
}
public static class TestPeople
{
    public const string Password="InitialTest!12345";
    private static readonly string Hash=BCrypt.Net.BCrypt.HashPassword(Password,4);
    public static void Seed(TrackingDb db)
    {
        db.Units.AddRange(new Unit { UnitCode="ADM",Name="系統管理" }, new Unit { UnitCode="RCV",Name="收發室" },new Unit { UnitCode="SEC1",Name="第一承辦組" },new Unit { UnitCode="SEC2",Name="第二承辦組" });
        foreach(var (emp,name,unit,role) in new[]{("000","管理員","ADM",Roles.Admin),("101","A","RCV",Roles.Reception),("201","B","SEC1",Roles.Staff),("202","C","SEC1",Roles.Staff)})
            db.Users.Add(new AppUser { EmpNo=emp,Name=name,UnitCode=unit,Role=role,PasswordHash=Hash });
        db.SaveChanges();
    }
}
