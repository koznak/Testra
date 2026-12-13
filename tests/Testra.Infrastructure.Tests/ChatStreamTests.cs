using System.Text;
using System.Text.Json;
using Testra.Application.Abstractions.Llm;
using Testra.Infrastructure.Llm;

namespace Testra.Infrastructure.Tests;

public class ChatStreamTests
{
    private const string First = "data: {\"choices\":[{\"delta\":{\"content\":\"hé\"}}]}\r\n\r\n";
    private sealed class Fragments(byte[] bytes) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            base.ReadAsync(buffer[..1], token);
    }

    private sealed class Sink(Action<AiDelta> action) : IProgress<AiDelta>
    {
        public void Report(AiDelta value) => action(value);
    }

    [Fact]
    public async Task Reassembles_fragmented_unicode_and_usage()
    {
        var output = new List<string>();
        var data = ": keepalive\n\n" + First + """
            data: {"choices":[{"delta":{"content":"llo"},"finish_reason":"stop"}]}

            data: {"choices":[],"usage":{"prompt_tokens":9,"completion_tokens":4}}

            data: [DONE]
            """ + "\n\n";
        var result = await ChatStream.ReadAsync(new Fragments(Encoding.UTF8.GetBytes(data)),
            new Sink(d => output.Add(d.Text)), default);
        Assert.Equal(["hé", "llo"], output);
        Assert.Equal(new AiCompletion("héllo", 9, 4), result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("data: {bad}\n\n")]
    [InlineData("data: {\"error\":{}}\n\n")]
    [InlineData("data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"length\"}]}\n\n")]
    public async Task Rejects_incomplete_or_failed_stream(string tail)
    {
        var stream = new Fragments(Encoding.UTF8.GetBytes(First + tail));
        await Assert.ThrowsAnyAsync<JsonException>(() => ChatStream.ReadAsync(stream, null, default));
    }

    [Fact]
    public async Task Cancellation_interrupts_stream()
    {
        using var stop = new CancellationTokenSource();
        var stream = new Fragments(Encoding.UTF8.GetBytes(First + First));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ChatStream.ReadAsync(stream, new Sink(_ => stop.Cancel()), stop.Token));
    }
}
