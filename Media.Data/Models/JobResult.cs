
namespace Media.Data.Models;

public class JobResult
{
    public Guid Id { get; set; }

    public Guid JobId { get; set; }

    public string? ThumbnailPath { get; set; }

    public string? OutputPath { get; set; }

    public string? MetadataJson { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Job? Job { get; set; }
}
