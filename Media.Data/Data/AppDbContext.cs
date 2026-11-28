
using Microsoft.EntityFrameworkCore;
using Media.Data.Models;

namespace Media.Data.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Video> Videos { get; set; }
    public DbSet<Job> Jobs { get; set; }
    public DbSet<JobResult> JobResults { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Video>()
            .HasMany(v => v.Jobs)
            .WithOne(j => j.Video)
            .HasForeignKey(j => j.VideoId);

        modelBuilder.Entity<Job>()
            .HasOne(j => j.JobResult)
            .WithOne(r => r.Job)
            .HasForeignKey<JobResult>(r => r.JobId);

        modelBuilder.Entity<JobResult>()
            .HasIndex(r => r.JobId)
            .IsUnique();
    }
}
