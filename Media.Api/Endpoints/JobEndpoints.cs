
using Microsoft.EntityFrameworkCore;
using Media.Data.Data;
using Media.Data.Models;

namespace Media.Api.Endpoints;

public static class JobEndpoints
{
    public static void MapJobEndpoints(this WebApplication app)
    {
        app.MapGet("/jobs", async (AppDbContext db) =>
        {
            var jobs = await db.Jobs
                .OrderByDescending(j => j.CreatedAt)
                .Select(j => new
                {
                    j.Id,
                    j.VideoId,
                    j.TaskType,
                    j.Status,
                    j.CreatedAt,
                    j.StartedAt,
                    j.CompletedAt
                })
                .ToListAsync();

            return Results.Ok(jobs);
        });

        app.MapGet("/jobs/{id:guid}", async (
            Guid id,
            AppDbContext db) =>
        {
            var job = await db.Jobs
                .Include(j => j.JobResult)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (job == null)
            {
                return Results.NotFound("Khong tim thay Job.");
            }

            return Results.Ok(new
            {
                job.Id,
                job.VideoId,
                job.TaskType,
                job.Status,
                job.CreatedAt,
                job.StartedAt,
                job.CompletedAt,

                Result = job.JobResult == null ? null : new
                {
                    job.JobResult.ThumbnailPath,
                    job.JobResult.OutputPath,
                    job.JobResult.MetadataJson
                }
            });
        });
    }
}
