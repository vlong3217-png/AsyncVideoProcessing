
namespace Media.Shared.Messages;

public class VideoProcessingMessage
{
    public Guid JobId { get; set; }

    public Guid VideoId { get; set; }

    public string TaskType { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;
}
