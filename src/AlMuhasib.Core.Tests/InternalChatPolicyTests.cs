using AlMuhasib.Core.Chat;
using AlMuhasib.Core.Enums;
using Xunit;

namespace AlMuhasib.Core.Tests;

public class InternalChatPolicyTests
{
    [Fact]
    public void DirectKey_OrdersPairAndRejectsSelf()
    {
        Assert.Equal("4:9", InternalChatPolicy.DirectKey(9, 4));
        Assert.Equal("4:9", InternalChatPolicy.DirectKey(4, 9));
        Assert.Throws<InvalidOperationException>(() => InternalChatPolicy.DirectKey(3, 3));
    }

    [Fact]
    public void InspectAttachment_RejectsExecutablesAndAcceptsPng()
    {
        Assert.Throws<InvalidOperationException>(() =>
            InternalChatPolicy.InspectAttachment("setup.exe", [0x01, 0x02, 0x03]));

        var disguised = new byte[] { 0x4D, 0x5A, 0x90, 0x00 };
        Assert.Throws<InvalidOperationException>(() =>
            InternalChatPolicy.InspectAttachment("report.pdf", disguised));

        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 };
        var inspection = InternalChatPolicy.InspectAttachment(@"C:\temp\logo.png", png);
        Assert.True(inspection.IsImage);
        Assert.Equal("logo.png", inspection.SafeFileName);
    }

    [Fact]
    public void BuildPreview_FlattensAndTruncates()
    {
        var preview = InternalChatPolicy.BuildPreview(ChatMessageKind.Text, "سطر\nثاني", null);
        Assert.Equal("سطر ثاني", preview);

        var image = InternalChatPolicy.BuildPreview(ChatMessageKind.Image, null, "a.png");
        Assert.Equal("صورة", image);

        var longText = new string('م', InternalChatPolicy.PreviewLength + 20);
        Assert.Equal(InternalChatPolicy.PreviewLength, InternalChatPolicy.BuildPreview(ChatMessageKind.Text, longText, null).Length);
    }

    [Theory]
    [InlineData(2, 2, 2, ChatDeliveryState.Read)]
    [InlineData(2, 2, 1, ChatDeliveryState.Delivered)]
    [InlineData(2, 1, 0, ChatDeliveryState.Sent)]
    [InlineData(0, 0, 0, ChatDeliveryState.Sent)]
    public void AggregateDelivery_MatchesRecipientProgress(int others, int delivered, int read, ChatDeliveryState expected)
    {
        Assert.Equal(expected, InternalChatPolicy.AggregateDelivery(others, delivered, read));
    }
}
