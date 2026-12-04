
using Media.Data.Models;
using Media.Data.Data;
using Microsoft.EntityFrameworkCore;
using Media.Api.DTOs;
using Media.Api.Services;
using Media.Shared.Messages;

namespace Media.Api.Endpoints;

public static class VideoEndpoints
{
    public static void MapVideoEndpoints(this WebApplication app)
    {
        app.MapPost("/videos", async (
            HttpRequest request,
            AppDbContext db,
            IWebHostEnvironment env,
            IConfiguration configuration) =>
        {
            var form = await request.ReadFormAsync();

            var file = form.Files.GetFile("file");

            if (file == null || file.Length == 0)
            {
                return Results.BadRequest("Vui long chon video de tai len.");
            }

            string[] allowedExtensions =
            {
                ".mp4", ".mov", ".avi", ".mkv"
            };

            string extension = Path.GetExtension(file.FileName).ToLower();

            if (!allowedExtensions.Contains(extension))
            {
                return Results.BadRequest("Dinh dang video khong hop le.");
            }

            var configuredStorage = configuration["Storage:RootPath"];
            var storageRoot = string.IsNullOrWhiteSpace(configuredStorage)
                ? Path.Combine(env.ContentRootPath, "Storage")
                : Path.GetFullPath(configuredStorage);

            string folderPath = Path.Combine(
                storageRoot,
                "Uploads"
            );

            Directory.CreateDirectory(folderPath);

            string newFileName = Guid.NewGuid() + extension;

            string filePath = Path.Combine(folderPath, newFileName);

            using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            var video = new Video
            {
                Id = Guid.NewGuid(),
                FileName = Path.GetFileName(file.FileName),
                FilePath = Path.Combine("Storage", "Uploads", newFileName),
                FileSize = file.Length,
                ContentType = file.ContentType,
                UploadedAt = DateTime.UtcNow
            };

            db.Videos.Add(video);

            await db.SaveChangesAsync();

            return Results.Created(
                $"/videos/{video.Id}",
                new
                {
                    video.Id,
                    video.FileName,
                    video.FileSize,
                    video.ContentType,
                    video.UploadedAt
                }
            );
        });

        app.MapGet("/videos", async (AppDbContext db) =>
        {
            var videos = await db.Videos
                .OrderByDescending(v => v.UploadedAt)
                .Select(v => new
                {
                    v.Id,
                    v.FileName,
                    v.FileSize,
                    v.ContentType,
                    v.UploadedAt
                })
                .ToListAsync();

            return Results.Ok(videos);
        });

        app.MapGet("/videos/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var video = await db.Videos
                .Include(v => v.Jobs)
                    .ThenInclude(j => j.JobResult)
                .FirstOrDefaultAsync(v => v.Id == id);

            if (video == null)
            {
                return Results.NotFound("Khong tim thay video.");
            }

            return Results.Ok(new
            {
                video.Id,
                video.FileName,
                video.FilePath,
                video.FileSize,
                video.ContentType,
                video.UploadedAt,
                Jobs = video.Jobs
                    .OrderByDescending(j => j.CreatedAt)
                    .Select(j => new
                    {
                        j.Id,
                        j.VideoId,
                        j.TaskType,
                        j.Status,
                        j.CreatedAt,
                        j.StartedAt,
                        j.CompletedAt,
                        Result = j.JobResult == null ? null : new
                        {
                            j.JobResult.ThumbnailPath,
                            j.JobResult.OutputPath,
                            j.JobResult.MetadataJson
                        }
                    })
            });
        });
        app.MapPost("/videos/{id:guid}/jobs", async (
            Guid id,
            CreateJobRequest request,
            AppDbContext db,
            RabbitMqService rabbitMq) =>
        {
            var video = await db.Videos.FindAsync(id);

            if (video == null)
            {
                return Results.NotFound("Khong tim thay video.");
            }

            if (string.IsNullOrWhiteSpace(request.TaskType))
            {
                return Results.BadRequest("Vui long chon loai xu ly.");
            }

            string[] allowedTasks =
            {
                "Thumbnail",
                "Metadata",
                "Convert"
            };

            var matchedTask = allowedTasks.FirstOrDefault(t =>
                string.Equals(t, request.TaskType.Trim(), StringComparison.OrdinalIgnoreCase));

            if (matchedTask == null)
            {
                return Results.BadRequest("Loai xu ly khong hop le.");
            }

            var job = new Job
            {
                Id = Guid.NewGuid(),
                VideoId = id,
                TaskType = matchedTask,
                Status = "Pending",
                CreatedAt = DateTime.UtcNow
            };

            db.Jobs.Add(job);

            await db.SaveChangesAsync();

            var message = new VideoProcessingMessage
            {
                JobId = job.Id,
                VideoId = video.Id,
                TaskType = job.TaskType,
                FilePath = video.FilePath
            };

            await rabbitMq.PublishAsync(message);

            return Results.Created(
                $"/jobs/{job.Id}",
                new
                {
                    job.Id,
                    job.VideoId,
                    job.TaskType,
                    job.Status,
                    job.CreatedAt
                }
            );
        });
    }
}
