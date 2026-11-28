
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
            IWebHostEnvironment env) =>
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

            string folderPath = Path.Combine(
                env.ContentRootPath,
                "Storage",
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
            var video = await db.Videos.FindAsync(id);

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
                video.UploadedAt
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

            if (!allowedTasks.Contains(
                request.TaskType.Trim(),
                StringComparer.OrdinalIgnoreCase))
            {
                return Results.BadRequest("Loai xu ly khong hop le.");
            }

            var job = new Job
            {
                Id = Guid.NewGuid(),
                VideoId = id,
                TaskType = request.TaskType.Trim(),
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
