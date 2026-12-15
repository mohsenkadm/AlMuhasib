namespace AlMuhasib.Core.Entities;

/// <summary>صف واحد تتزايد مراجعته عند كل رسالة أو قراءة حتى تنتبه الحاسبات الأخرى.</summary>
public class ChatSignal : BaseEntity, IInternalChatEntity
{
    public const int SingletonId = 1;
    public long Revision { get; set; }
}
