namespace AlMuhasib.Core.Enums;

public enum ChatConversationKind
{
    Direct = 0,
    Group = 1
}

public enum ChatMessageKind
{
    Text = 0,
    Image = 1,
    File = 2,
    System = 3
}

public enum ChatDeliveryState
{
    None = 0,
    Sent = 1,
    Delivered = 2,
    Read = 3
}
