namespace AlMuhasib.UI.Models;

public sealed class TaskChoice<T>
{
    public TaskChoice(T value, string label)
    {
        Value = value;
        Label = label;
    }

    public T Value { get; }
    public string Label { get; }
}

public sealed class TaskTimelineRow
{
    public string ActorName { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string TimeDisplay { get; init; } = string.Empty;
    public string KindLabel { get; init; } = string.Empty;
    public string IconKind { get; init; } = "InformationOutline";
}

public sealed class TaskAttachmentRow
{
    public int Id { get; init; }
    public string FileName { get; init; } = string.Empty;
    public string SizeDisplay { get; init; } = string.Empty;
}
