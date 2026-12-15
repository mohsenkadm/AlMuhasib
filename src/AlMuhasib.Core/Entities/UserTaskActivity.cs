using AlMuhasib.Core.Enums;

namespace AlMuhasib.Core.Entities;

/// <summary>سجل زمني لتحديثات المهمة وتعليقاتها.</summary>
public class UserTaskActivity : BaseEntity
{
    public int TaskId { get; set; }
    public int UserId { get; set; }
    public UserTaskActivityKind Kind { get; set; }
    public string Message { get; set; } = string.Empty;

    public UserTask Task { get; set; } = null!;
    public User User { get; set; } = null!;
}
