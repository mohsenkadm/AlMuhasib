using AlMuhasib.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlMuhasib.Infrastructure.Data.Configurations;

public class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("ChatConversations");
        builder.Property(x => x.Title).HasMaxLength(80);
        builder.Property(x => x.DirectKey).HasMaxLength(32);
        builder.Property(x => x.LastMessagePreview).HasMaxLength(160);
        builder.HasIndex(x => x.DirectKey)
            .IsUnique()
            .HasFilter("[DirectKey] IS NOT NULL AND [IsDeleted] = 0");
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatMemberConfiguration : IEntityTypeConfiguration<ChatMember>
{
    public void Configure(EntityTypeBuilder<ChatMember> builder)
    {
        builder.ToTable("ChatMembers");
        builder.HasIndex(x => new { x.ConversationId, x.UserId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.UserId);
        builder.HasOne<ChatConversation>()
            .WithMany()
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("ChatMessages");
        builder.Property(x => x.SenderName).HasMaxLength(200);
        builder.Property(x => x.Body).HasMaxLength(4000);
        builder.Property(x => x.ClientMessageId).HasMaxLength(64);
        builder.HasIndex(x => new { x.ConversationId, x.Id });
        builder.HasIndex(x => new { x.SenderUserId, x.ClientMessageId })
            .IsUnique()
            .HasFilter("[ClientMessageId] IS NOT NULL AND [IsDeleted] = 0");
        builder.HasOne<ChatConversation>()
            .WithMany()
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatAttachmentConfiguration : IEntityTypeConfiguration<ChatAttachment>
{
    public void Configure(EntityTypeBuilder<ChatAttachment> builder)
    {
        builder.ToTable("ChatAttachments");
        builder.Property(x => x.OriginalFileName).HasMaxLength(180);
        builder.Property(x => x.ContentType).HasMaxLength(120);
        builder.Property(x => x.Content).HasColumnType("varbinary(max)");
        builder.HasIndex(x => x.MessageId);
        builder.HasOne<ChatMessage>()
            .WithMany()
            .HasForeignKey(x => x.MessageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatReceiptConfiguration : IEntityTypeConfiguration<ChatReceipt>
{
    public void Configure(EntityTypeBuilder<ChatReceipt> builder)
    {
        builder.ToTable("ChatReceipts");
        builder.HasIndex(x => new { x.MessageId, x.UserId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
        builder.HasOne<ChatMessage>()
            .WithMany()
            .HasForeignKey(x => x.MessageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatPresenceConfiguration : IEntityTypeConfiguration<ChatPresence>
{
    public void Configure(EntityTypeBuilder<ChatPresence> builder)
    {
        builder.ToTable("ChatPresences");
        builder.Property(x => x.MachineName).HasMaxLength(120);
        builder.HasIndex(x => x.UserId)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ChatSignalConfiguration : IEntityTypeConfiguration<ChatSignal>
{
    public void Configure(EntityTypeBuilder<ChatSignal> builder)
    {
        builder.ToTable("ChatSignals");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.HasIndex(x => x.Revision);
    }
}
