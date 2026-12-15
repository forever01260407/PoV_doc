using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PaperTrail.Data;
using Xunit;

namespace PaperTrail.Tests;

public class HttpTests
{
    [Fact] public async Task RealForms_DirectLogin_HandoffAndPermissions()
    {
        using var factory=new TestFactory();
        using var a=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using var b=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using var c=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using (var scope=factory.Services.CreateScope()) TestPeople.Seed(scope.ServiceProvider.GetRequiredService<TrackingDb>());
        var anonymous=await a.GetAsync("/"); Assert.Equal(HttpStatusCode.Redirect,anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await a.PostAsync("/Account/Login",Form(new(){["EmpNo"]="101",["Password"]=TestPeople.Password}))).StatusCode);
        await Login(a,"101"); await Login(b,"201"); await Login(c,"202");
        Assert.Equal(HttpStatusCode.OK,(await b.GetAsync("/Documents/Create")).StatusCode);
        await AssertForbidden(a,"/Admin");
        var createHtml=await a.GetStringAsync("/Documents/Create");
        var created=await a.PostAsync("/Documents/Create",Form(new(){["__RequestVerificationToken"]=Token(createHtml),["Subject"]="HTTP 展示測試",["RecvNo"]="TEST-001"}));
        Assert.Equal(HttpStatusCode.Redirect,created.StatusCode);
        var detailUrl=created.Headers.Location!.ToString();
        var docNo=Regex.Match(detailUrl,@"DOC-\d{4}-\d+").Value;
        Assert.NotEmpty(docNo);
        Assert.Equal(HttpStatusCode.NotFound,(await c.GetAsync(detailUrl)).StatusCode);
        var detail=await a.GetStringAsync(detailUrl);
        Assert.Contains("HTTP 展示測試",WebUtility.HtmlDecode(detail));
        var qr=await a.GetAsync("/Documents/Qr/"+docNo); Assert.Equal("image/png",qr.Content.Headers.ContentType!.MediaType);
        Assert.Equal(new byte[]{137,80,78,71,13,10,26,10},(await qr.Content.ReadAsByteArrayAsync()).Take(8));
        var sent=await a.PostAsync("/Documents/Act",Form(new(){["__RequestVerificationToken"]=Token(detail),["DocNo"]=docNo,["RowVersion"]=Value(detail,"RowVersion"),["ToEmpNo"]="201",["operation"]="SEND"}));
        Assert.Equal(HttpStatusCode.Redirect,sent.StatusCode);
        var incoming=await b.GetStringAsync(detailUrl);
        Assert.Contains("待簽收",WebUtility.HtmlDecode(incoming));
        var accepted=await b.PostAsync("/Documents/Act",Form(new(){["__RequestVerificationToken"]=Token(incoming),["DocNo"]=docNo,["RowVersion"]=Value(incoming,"RowVersion"),["operation"]="ACCEPT"}));
        Assert.Equal(HttpStatusCode.Redirect,accepted.StatusCode);
        using(var scope=factory.Services.CreateScope()) { var d=await scope.ServiceProvider.GetRequiredService<TrackingDb>().Documents.FindAsync(docNo); Assert.Equal("201",d!.HolderEmpNo); }
        Assert.Equal(HttpStatusCode.OK,(await b.GetAsync("/Documents/Qr/"+docNo)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await c.GetAsync("/Documents/Qr/"+docNo)).StatusCode);
        var bDetail=await b.GetStringAsync(detailUrl);
        await b.PostAsync("/Documents/Act",Form(new(){["__RequestVerificationToken"]=Token(bDetail),["DocNo"]=docNo,["RowVersion"]=Value(bDetail,"RowVersion"),["operation"]="CLOSE"}));
        Assert.Contains("已結案",WebUtility.HtmlDecode(await b.GetStringAsync(detailUrl)));
        Assert.Equal(HttpStatusCode.NotFound,(await a.GetAsync("/App_Data/demo-login.txt")).StatusCode);
        var home=await a.GetAsync("/"); Assert.Contains("no-store",home.Headers.CacheControl!.ToString());
    }

    [Fact] public async Task StaffCanInitiatePrintAndSendToReception()
    {
        using var factory=new TestFactory();
        using var staff=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using(var scope=factory.Services.CreateScope()) TestPeople.Seed(scope.ServiceProvider.GetRequiredService<TrackingDb>());
        await Login(staff,"201");
        var form=await staff.GetStringAsync("/Documents/Create");
        Assert.Contains("第一承辦組",WebUtility.HtmlDecode(form));
        var created=await staff.PostAsync("/Documents/Create",Form(new(){["__RequestVerificationToken"]=Token(form),["Subject"]="承辦組主動發起送件",["RecvNo"]="STAFF-001"}));
        Assert.Equal(HttpStatusCode.Redirect,created.StatusCode);
        var detailUrl=created.Headers.Location!.ToString();
        var id=Regex.Match(detailUrl,@"DOC-\d{4}-\d+").Value;
        Assert.Equal(HttpStatusCode.OK,(await staff.GetAsync("/Documents/Label/"+id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await staff.GetAsync("/Documents/Qr/"+id)).StatusCode);
        var detail=await staff.GetStringAsync(detailUrl);
        await staff.PostAsync("/Documents/Act",Form(new(){["__RequestVerificationToken"]=Token(detail),["DocNo"]=id,["RowVersion"]=Value(detail,"RowVersion"),["ToEmpNo"]="101",["operation"]="SEND"}));
        using var check=factory.Services.CreateScope();
        var db=check.ServiceProvider.GetRequiredService<TrackingDb>();
        var d=await db.Documents.FindAsync(id);
        Assert.Equal("201",d!.HolderEmpNo); Assert.Equal("PENDING",d.Status);
        var creator=await db.DocumentEvents.SingleAsync(e=>e.DocNo==id && e.Action=="CREATE");
        Assert.Equal("201",creator.ByEmpNo); Assert.Equal("第一承辦組",creator.ByUnit);
    }

    [Fact] public async Task LockoutTriggersAfterFiveFailures_AndBlocksCorrectPassword()
    {
        using var factory=new TestFactory(); using var client=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using(var scope=factory.Services.CreateScope()) TestPeople.Seed(scope.ServiceProvider.GetRequiredService<TrackingDb>());
        for(var i=0;i<5;i++) {
            var html=await client.GetStringAsync("/Account/Login");
            await client.PostAsync("/Account/Login",Form(new(){["__RequestVerificationToken"]=Token(html),["EmpNo"]="101",["Password"]="wrong"}));
        }
        var loginHtml=await client.GetStringAsync("/Account/Login");
        var locked=await client.PostAsync("/Account/Login",Form(new(){["__RequestVerificationToken"]=Token(loginHtml),["EmpNo"]="101",["Password"]=TestPeople.Password}));
        Assert.Equal(HttpStatusCode.OK,locked.StatusCode);
        using var check=factory.Services.CreateScope(); var u=await check.ServiceProvider.GetRequiredService<TrackingDb>().Users.FindAsync("101");
        Assert.True(u!.LockedUntil>DateTime.UtcNow); Assert.Equal(0,u.FailedCount);
    }

    [Fact] public async Task DisabledUserLosesExistingSession()
    {
        using var factory=new TestFactory(); using var client=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using(var scope=factory.Services.CreateScope()) TestPeople.Seed(scope.ServiceProvider.GetRequiredService<TrackingDb>());
        await Login(client,"201");
        using(var scope=factory.Services.CreateScope()) { var db=scope.ServiceProvider.GetRequiredService<TrackingDb>(); (await db.Users.FindAsync("201"))!.IsActive=false; await db.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Redirect,(await client.GetAsync("/")).StatusCode);
    }

    [Fact] public async Task OptionalPasswordChangeAcceptsThreeCharacters()
    {
        using var factory=new TestFactory(); using var client=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using(var scope=factory.Services.CreateScope()) {
            var db=scope.ServiceProvider.GetRequiredService<TrackingDb>(); TestPeople.Seed(db);
            (await db.Users.FindAsync("101"))!.MustChangePassword=true; await db.SaveChangesAsync();
        }
        await Login(client,"101");
        var change=await client.GetStringAsync("/Account/ChangePassword");
        var result=await client.PostAsync("/Account/ChangePassword",Form(new(){["__RequestVerificationToken"]=Token(change),["CurrentPassword"]=TestPeople.Password,["NewPassword"]="101",["ConfirmPassword"]="101"}));
        Assert.Equal(HttpStatusCode.Redirect,result.StatusCode);
        var home=await client.GetStringAsync("/");
        await client.PostAsync("/Account/Logout",Form(new(){["__RequestVerificationToken"]=Token(home)}));
        await Login(client,"101","101");
    }

    [Fact] public async Task AdminCreatesAndResetsAccountWithEmployeeNumberPassword()
    {
        using var factory=new TestFactory(); using var admin=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using var employee=factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect=false });
        using(var scope=factory.Services.CreateScope()) TestPeople.Seed(scope.ServiceProvider.GetRequiredService<TrackingDb>());
        await Login(admin,"000");
        var form=await admin.GetStringAsync("/Admin/UserEdit");
        var created=await admin.PostAsync("/Admin/UserEdit",Form(new(){["__RequestVerificationToken"]=Token(form),["isNew"]="true",["EmpNo"]="901",["Name"]="測試同仁",["UnitCode"]="SEC1",["Role"]="Staff",["IsActive"]="true"}));
        Assert.Equal(HttpStatusCode.Redirect,created.StatusCode);
        await Login(employee,"901","901");
        var list=await admin.GetStringAsync("/Admin");
        await admin.PostAsync("/Admin/ResetPassword",Form(new(){["__RequestVerificationToken"]=Token(list),["empNo"]="901"}));
        Assert.Equal(HttpStatusCode.Redirect,(await employee.GetAsync("/")).StatusCode);
        await Login(employee,"901","901");
    }

    private static async Task Login(HttpClient client,string emp,string? password=null)
    {
        var html=await client.GetStringAsync("/Account/Login");
        var login=await client.PostAsync("/Account/Login",Form(new(){["__RequestVerificationToken"]=Token(html),["EmpNo"]=emp,["Password"]=password??TestPeople.Password}));
        Assert.Equal(HttpStatusCode.Redirect,login.StatusCode);
        Assert.DoesNotContain("ChangePassword",login.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK,(await client.GetAsync("/")).StatusCode);
    }
    private static FormUrlEncodedContent Form(Dictionary<string,string> values)=>new(values);
    private static async Task AssertForbidden(HttpClient client,string url) {
        var response=await client.GetAsync(url); Assert.Equal(HttpStatusCode.Redirect,response.StatusCode);
        Assert.Contains("/Account/Denied",response.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(response.Headers.Location)).StatusCode);
    }
    private static string Token(string html)=>Value(html,"__RequestVerificationToken");
    private static string Value(string html,string name) {
        var tag=Regex.Matches(html,"<input[^>]+>").Cast<Match>().First(m=>m.Value.Contains($"name=\"{name}\""));
        return WebUtility.HtmlDecode(Regex.Match(tag.Value,"value=\"([^\"]*)\"").Groups[1].Value);
    }
}

public class TestFactory : WebApplicationFactory<Program>
{
    private readonly string path=Path.Combine(Path.GetTempPath(),"papertrail-http-"+Guid.NewGuid()+".db");
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_,config)=>config.AddInMemoryCollection(new Dictionary<string,string?> { ["Demo:Enabled"]="false" }));
        builder.ConfigureServices(services=> {
            services.RemoveAll<DbContextOptions<TrackingDb>>(); services.RemoveAll<IDbContextOptionsConfiguration<TrackingDb>>();
            services.AddDbContext<TrackingDb>(o=>o.UseSqlite($"Data Source={path};Pooling=False"));
        });
    }
    protected override void Dispose(bool disposing) { base.Dispose(disposing); if(disposing && File.Exists(path)) File.Delete(path); }
}
