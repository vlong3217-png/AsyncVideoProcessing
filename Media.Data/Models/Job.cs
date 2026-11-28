
namespace Media.Data.Models;

public class Job
{
    public Guid Id { get; set; }

    public Guid VideoId { get; set; }

    public string TaskType { get; set; } = string.Empty;

    public string Status { get; set; } = "Pending";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public Video? Video { get; set; }

    public JobResult? JobResult { get; set; }
}
