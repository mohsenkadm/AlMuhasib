namespace AlMuhasib.Core.Entities;

/// <summary>تكليف موظف بمهمة. المستخدم الأساسي يبقى أيضاً في UserTask.UserId.</summary>
public class UserTaskAssignee : BaseEntity
{
    public int TaskId { get; set; }
    public int UserId { get; set; }

    public UserTask Task { get; set; } = null!;
    public User User { get; set; } = null!;
}
