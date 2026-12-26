using AlMuhasib.Core.Enums;
using AlMuhasib.Core.Interfaces;

namespace Qaid.Widgets.Runtime;

public sealed class WidgetCurrentUser : ICurrentUserService
{
    public string Username { get; set; } = "Widgets";
    public string FullName { get; set; } = string.Empty;
    public int? UserId { get; set; }
    public UserRole Role { get; set; } = UserRole.User;
    public bool IsAdmin => Role == UserRole.Admin;

    public bool CanView(string screenName) => true;
    public bool CanAdd(string screenName) => false;
    public bool CanEdit(string screenName) => false;
    public bool CanDelete(string screenName) => false;
    public bool CanPrint(string screenName) => false;
    public bool CanExport(string screenName) => false;
    public bool CanEditPrice(string screenName) => false;
    public bool IsViewOnly(string screenName) => true;
}
