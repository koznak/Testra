using FluentAssertions;
using Testra.Application.Common;

namespace Testra.Application.Tests;

/// <summary>
/// The response body must never be handed to a UI text control unbounded:
/// text layout runs on the UI thread and multi-megabyte bodies freeze the window.
/// </summary>
public class ResponseBodyFormatterTests
{
    [Fact]
    public void Format_EmptyBody_ReturnsEmptyPreview()
    {
        var result = ResponseBodyFormatter.Format(string.Empty);

        result.Text.Should().BeEmpty();
        result.Note.Should().BeEmpty();
        result.IsPartial.Should().BeFalse();
    }

    [Fact]
    public void Format_SmallJson_IsPrettyPrinted_AndNotPartial()
    {
        var result = ResponseBodyFormatter.Format("""{"a":1,"b":[2,3]}""");

        result.Text.Should().Contain(Environment.NewLine, "indented JSON spans lines");
        result.Text.Should().Contain("\"a\": 1");
        result.IsPartial.Should().BeFalse();
        result.Note.Should().BeEmpty();
    }

    [Fact]
    public void Format_InvalidJson_IsReturnedVerbatim()
    {
        const string raw = "not json at all";

        var result = ResponseBodyFormatter.Format(raw);

        result.Text.Should().Be(raw);
        result.IsPartial.Should().BeFalse();
    }

    [Fact]
    public void Format_LargeBody_IsCappedAndFlaggedPartial()
    {
        var body = new string('x', ResponseBodyFormatter.DefaultPreviewLimit + 5_000);

        var result = ResponseBodyFormatter.Format(body);

        result.Text.Length.Should().Be(ResponseBodyFormatter.DefaultPreviewLimit,
            "a bounded preview keeps text layout cheap");
        result.IsPartial.Should().BeTrue();
        result.Note.Should().Contain("Preview limited");
    }

    [Fact]
    public void Format_MediumBody_IsNotReformatted_ButFlagged()
    {
        // Between the inline limit and the preview cap: valid JSON, yet re-indenting
        // it would inflate the text handed to layout.
        var body = "[" + string.Join(',', Enumerable.Repeat("1", 7_500)) + "]"; // ~15,001 chars

        body.Length.Should().BeInRange(
            ResponseBodyFormatter.DefaultInlineLimit + 1,
            ResponseBodyFormatter.DefaultPreviewLimit);

        var result = ResponseBodyFormatter.Format(body);

        result.Text.Should().Be(body, "medium bodies are shown as-is, not re-serialized");
        result.IsPartial.Should().BeTrue();
        result.Note.Should().Contain("Large response");
    }

    [Fact]
    public void Format_PreservesFullBodySeparately_SoCopyIsLossless()
    {
        var body = new string('y', ResponseBodyFormatter.DefaultPreviewLimit * 3);

        var result = ResponseBodyFormatter.Format(body);

        result.Text.Length.Should().Be(ResponseBodyFormatter.DefaultPreviewLimit);
        body.Length.Should().BeGreaterThan(result.Text.Length, "the caller keeps the original for copying");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(ResponseBodyFormatter.DefaultInlineLimit)]
    public void Format_AtOrBelowInlineLimit_IsNotPartial(int length)
    {
        var result = ResponseBodyFormatter.Format(new string('a', length));

        result.IsPartial.Should().BeFalse();
        result.Note.Should().BeEmpty();
    }
}
