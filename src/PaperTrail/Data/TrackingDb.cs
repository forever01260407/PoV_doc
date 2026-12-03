using Microsoft.EntityFrameworkCore;
using PaperTrail.Models;

namespace PaperTrail.Data;

public class TrackingDb(DbContextOptions<TrackingDb> options) : DbContext(options)
{
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Handoff> Handoffs => Set<Handoff>();
    public DbSet<DocumentEvent> DocumentEvents => Set<DocumentEvent>();
    public DbSet<DocNoSequence> DocNoSequence => Set<DocNoSequence>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>().HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitCode).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Document>().HasOne(x => x.Holder).WithMany().HasForeignKey(x => x.HolderEmpNo).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Handoff>().HasOne(x => x.Document).WithMany(x => x.Handoffs).HasForeignKey(x => x.DocNo).OnDelete(DeleteBehavior.Restrict);
        b.Entity<DocumentEvent>().HasOne(x => x.Document).WithMany(x => x.Events).HasForeignKey(x => x.DocNo).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Handoff>().HasIndex(x => x.DocNo).IsUnique().HasFilter("\"Result\" IS NULL");
        b.Entity<Handoff>().HasIndex(x => new { x.ToEmpNo, x.Result });
        b.Entity<DocumentEvent>().HasIndex(x => new { x.DocNo, x.At });
        b.Entity<Document>().HasIndex(x => new { x.HolderEmpNo, x.Status });
    }
}
