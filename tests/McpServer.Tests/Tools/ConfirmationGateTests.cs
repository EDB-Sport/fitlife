using System.Text.Json;
using McpServer.Tools;
using ModelContextProtocol.Protocol;

namespace McpServer.Tests.Tools;

/// <summary>
/// The confirmation gate every changing member tool goes through (#704): without <c>confirm: true</c> it says what the tool would do
/// and sends nothing to Booking; with it, it runs the call. The test needs no real tool: the action is a counter.
/// </summary>
public sealed class ConfirmationGateTests
{
    private static readonly Guid ClassSessionId = Guid.Parse("6f1f6d0e-0b0e-4a6e-9a43-3c6a0d6f0011");

    [Test]
    public async Task ConfirmGate_WithoutConfirm_ReturnsWhatItWouldDoAndCallsNothing()
    {
        // Arrange
        int calls = 0;

        // Act
        CallToolResult result = await ConfirmationGate.RunAsync("reserve_seat", ClassSessionId, confirm: false, () =>
        {
            calls++;
            return Task.FromResult(new CallToolResult());
        }).ConfigureAwait(false);

        // Assert
        using var answer = JsonDocument.Parse(Text(result));
        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.Zero);
            Assert.That(result.IsError, Is.Not.True);
            Assert.That(answer.RootElement.GetProperty("tool").GetString(), Is.EqualTo("reserve_seat"));
            Assert.That(answer.RootElement.GetProperty("classSessionId").GetGuid(), Is.EqualTo(ClassSessionId));
            Assert.That(answer.RootElement.GetProperty("confirmed").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task ConfirmGate_WithConfirm_RunsTheAction()
    {
        // Arrange
        int calls = 0;
        var fromTheAction = new CallToolResult { Content = [new TextContentBlock { Text = "done" }] };

        // Act
        CallToolResult result = await ConfirmationGate.RunAsync("reserve_seat", ClassSessionId, confirm: true, () =>
        {
            calls++;
            return Task.FromResult(fromTheAction);
        }).ConfigureAwait(false);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(result, Is.SameAs(fromTheAction));
        });
    }

    private static string Text(CallToolResult result)
    {
        return result.Content.OfType<TextContentBlock>().Single().Text;
    }
}
