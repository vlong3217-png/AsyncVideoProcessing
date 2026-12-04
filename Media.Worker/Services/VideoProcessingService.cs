using System.Text.Json;
using Media.Data.Models;
using Microsoft.EntityFrameworkCore;
using Media.Data.Data;
using System.Diagnostics;

namespace Media.Worker.Services;

public class VideoProcessingService
{
    private readonly AppDbContext _db;
    private readonly ILogger<VideoProcessingService> _logger;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public VideoProcessingService(
        AppDbContext db,
        ILogger<VideoProcessingService> logger,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        _db = db;
        _logger = logger;
        _environment = environment;
        _configuration = configuration;
    }

    public async Task ProcessAsync(Guid jobId)
    {
        var job = await _db.Jobs
            .Include(j => j.Video)
            .FirstOrDefaultAsync(j => j.Id == jobId);

        if (job == null)
        {
            _logger.LogWarning("Job {JobId} not found.", jobId);
            return;
        }

        try
        {
            if (job.Video == null)
            {
                throw new InvalidOperationException("Video information not found.");
            }

            job.Status = "Processing";
            job.StartedAt ??= DateTime.UtcNow;
            await _db.SaveChangesAsync();

            _logger.LogInformation(
                "Processing Job {JobId}, Task {TaskType}",
                job.Id,
                job.TaskType);

            var storageRoot = GetStorageRootPath();
            var inputPath = ResolveStorageFilePath(storageRoot, job.Video.FilePath);

            if (!File.Exists(inputPath))
            {
                throw new FileNotFoundException(
                    "Video file not found.",
                    inputPath);
            }

            var normalizedTaskType = job.TaskType.Trim().ToLowerInvariant();

            switch (normalizedTaskType)
            {
                case "convert":
                    await ProcessConvertAsync(job, storageRoot, inputPath);
                    break;
                case "metadata":
                    await ProcessMetadataAsync(job, inputPath);
                    break;
                case "thumbnail":
                    await ProcessThumbnailAsync(job, storageRoot, inputPath);
                    break;
                default:
                    throw new NotSupportedException($"Unsupported task type: {job.TaskType}");
            }

            job.Status = "Completed";
            job.CompletedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            job.Status = "Failed";
            job.CompletedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            _logger.LogError(
                ex,
                "Job {JobId} failed.",
                jobId);
        }
    }

    private async Task<JobResult> GetOrCreateJobResultAsync(Guid jobId)
    {
        var result = await _db.JobResults
            .FirstOrDefaultAsync(r => r.JobId == jobId);

        if (result == null)
        {
            result = new JobResult
            {
                Id = Guid.NewGuid(),
                JobId = jobId,
                CreatedAt = DateTime.UtcNow
            };

            _db.JobResults.Add(result);
        }

        return result;
    }

    private string GetStorageRootPath()
    {
        var configuredStorage = _configuration["Storage:RootPath"];
        if (!string.IsNullOrWhiteSpace(configuredStorage))
        {
            return Path.GetFullPath(configuredStorage);
        }

        return Path.GetFullPath(
            Path.Combine(
                _environment.ContentRootPath,
                "..",
                "Media.Api",
                "Storage"));
    }

    private static string ResolveStorageFilePath(string storageRoot, string relativePath)
    {
        var normalized = relativePath
            .Replace('\\', '/')
            .TrimStart('/');

        if (normalized.StartsWith("Storage/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["Storage/".Length..];
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return Path.GetFullPath(Path.Combine(new[] { storageRoot }.Concat(segments).ToArray()));
    }

    private async Task ProcessConvertAsync(
        Job job,
        string storageRoot,
        string inputPath)
    {
        var convertedFolder = Path.Combine(
            storageRoot,
            "Converted");

        Directory.CreateDirectory(convertedFolder);

        var fileName = $"{job.Id}.mp4";
        var convertOutputPath = Path.Combine(convertedFolder, fileName);

        await ConvertVideoAsync(inputPath, convertOutputPath);

        var result = await GetOrCreateJobResultAsync(job.Id);
        result.OutputPath = Path.Combine("Storage", "Converted", fileName);

        _logger.LogInformation(
            "Video converted for Job {JobId}: {OutputPath}",
            job.Id,
            result.OutputPath);
    }

    private async Task ProcessMetadataAsync(
        Job job,
        string inputPath)
    {
        var metadataJson = await ExtractMetadataAsync(inputPath);

        var result = await GetOrCreateJobResultAsync(job.Id);
        result.MetadataJson = metadataJson;

        _logger.LogInformation(
            "Metadata extracted for Job {JobId}",
            job.Id);
    }

    private async Task ProcessThumbnailAsync(
        Job job,
        string storageRoot,
        string inputPath)
    {
        var thumbnailFolder = Path.Combine(
            storageRoot,
            "Thumbnails");

        Directory.CreateDirectory(thumbnailFolder);

        var fileName = $"{job.Id}.jpg";
        var thumbnailOutputPath = Path.Combine(thumbnailFolder, fileName);

        await CreateThumbnailAsync(inputPath, thumbnailOutputPath, "00:00:01");

        if (!File.Exists(thumbnailOutputPath))
        {
            // Fallback for videos shorter than 1 second
            await CreateThumbnailAsync(inputPath, thumbnailOutputPath, "00:00:00");
        }

        if (!File.Exists(thumbnailOutputPath))
        {
            throw new Exception("Thumbnail image was not created.");
        }

        var result = await GetOrCreateJobResultAsync(job.Id);
        result.ThumbnailPath = Path.Combine("Storage", "Thumbnails", fileName);

        _logger.LogInformation(
            "Thumbnail created for Job {JobId}: {ThumbnailPath}",
            job.Id,
            result.ThumbnailPath);
    }

    private static async Task CreateThumbnailAsync(
        string inputPath,
        string outputPath,
        string timestamp)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-ss");
        startInfo.ArgumentList.Add(timestamp);
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("-frames:v");
        startInfo.ArgumentList.Add("1");
        startInfo.ArgumentList.Add("-q:v");
        startInfo.ArgumentList.Add("2");
        startInfo.ArgumentList.Add(outputPath);

        using var process = new Process();
        process.StartInfo = startInfo;

        process.Start();

        var error = await process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new Exception("FFmpeg error: " + error);
        }
    }

    private async Task<string> ExtractMetadataAsync(string inputPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "ffprobe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-v");
        startInfo.ArgumentList.Add("quiet");
        startInfo.ArgumentList.Add("-print_format");
        startInfo.ArgumentList.Add("json");
        startInfo.ArgumentList.Add("-show_format");
        startInfo.ArgumentList.Add("-show_streams");
        startInfo.ArgumentList.Add(inputPath);

        using var process = new Process();
        process.StartInfo = startInfo;

        process.Start();

        var output = await process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new Exception("FFprobe error: " + error);
        }

        return output;
    }

    private async Task ConvertVideoAsync(
        string inputPath,
        string outputPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-y");
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(inputPath);

        startInfo.ArgumentList.Add("-c:v");
        startInfo.ArgumentList.Add("libx264");

        startInfo.ArgumentList.Add("-preset");
        startInfo.ArgumentList.Add("medium");

        startInfo.ArgumentList.Add("-crf");
        startInfo.ArgumentList.Add("23");

        startInfo.ArgumentList.Add("-c:a");
        startInfo.ArgumentList.Add("aac");

        startInfo.ArgumentList.Add("-b:a");
        startInfo.ArgumentList.Add("128k");

        startInfo.ArgumentList.Add("-movflags");
        startInfo.ArgumentList.Add("+faststart");

        startInfo.ArgumentList.Add(outputPath);

        using var process = new Process();
        process.StartInfo = startInfo;

        process.Start();

        var error = await process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new Exception("FFmpeg conversion error: " + error);
        }

        if (!File.Exists(outputPath))
        {
            throw new Exception("Converted video was not created.");
        }
    }


}
