using Beep.StreamingEvents.Web.Web.Components.Shared;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Messages;

public sealed class MessageValueFormatterTest
{
    [Fact]
    public void Format_ReturnsSyntaxHighlightedMarkup_ForJsonPayload()
    {
        var result = MessageValueFormatter.Format(
            "{\"name\":\"<tag>\",\"count\":2,\"active\":true,\"missing\":null}",
            "json");

        Assert.True(result.IsJson);
        Assert.Contains("beep-message-json-key", result.HighlightedMarkup.Value);
        Assert.Contains("beep-message-json-number", result.HighlightedMarkup.Value);
        Assert.Contains("beep-message-json-boolean", result.HighlightedMarkup.Value);
        Assert.Contains("beep-message-json-null", result.HighlightedMarkup.Value);
        Assert.Contains("&lt;tag&gt;", result.HighlightedMarkup.Value);
    }

    [Fact]
    public void Format_LeavesBase64PayloadRaw()
    {
        var result = MessageValueFormatter.Format("U0FNUExFLUJZVEVT", "base64");

        Assert.False(result.IsJson);
        Assert.Equal("U0FNUExFLUJZVEVT", result.PrettyText);
    }
}