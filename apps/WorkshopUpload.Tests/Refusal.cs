using AwesomeAssertions;

namespace WorkshopUpload.Tests;

/// <summary>Asserts a refusal: its exact message and exit code 1.</summary>
internal static class Refusal
{
    public static void ShouldRefuse(Action act, string message)
    {
        var refusal = act.Should().Throw<RefusalException>().Which;
        refusal.Message.Should().Be(message);
        refusal.ExitCode.Should().Be(1);
    }

    public static async Task ShouldRefuseAsync(Func<Task> act, string message)
    {
        var refusal = (await act.Should().ThrowAsync<RefusalException>()).Which;
        refusal.Message.Should().Be(message);
        refusal.ExitCode.Should().Be(1);
    }
}
