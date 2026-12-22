using Zinc.Cli;

namespace Zinc.Tests;

public class CliErrorTests
{
    [Theory]
    [InlineData("terminal")]
    [InlineData("pane")]
    [InlineData("workspace")]
    [InlineData("window")]
    public void MissingTargetPointsToItsOwnList(string kind)
    {
        var request = CliCommandLine.Parse([kind, "focus", $"--{kind}", "42"]).Request!;
        request.Caller = 3;
        var message = CliText.TargetNotFound(request);
        Assert.Contains("42 not found.", message);
        Assert.Contains($"Run zn {kind} list", message);
        Assert.Equal($"{kind} list", CliCommandLine.Parse([kind, "list"]).Request?.Cmd);
    }

    [Fact]
    public void MissingCallerAndNoOpenWindowNeedDifferentAdvice()
    {
        var request = CliCommandLine.Parse(["terminal", "read"]).Request!;
        Assert.Contains("zn window new", CliText.TargetNotFound(request));
        request.Caller = 42;
        Assert.Contains("--terminal N", CliText.TargetNotFound(request));
    }

    [Fact]
    public void ConnectionErrorsDistinguishAccessFromAvailability()
    {
        Assert.Contains("Access was denied", CliPipe.ConnectionError(false, new UnauthorizedAccessException()));
        Assert.Contains("Make sure Zinc is running", CliPipe.ConnectionError(false, new TimeoutException()));
        Assert.Equal(CliPipe.ConnectionError(false), CliPipe.ConnectionError(false, new IOException()));
    }

    [Fact]
    public void LostRepliesNeverRecommendRepeatingACommand()
    {
        var message = CliPipe.ConnectionError(true);
        Assert.Contains("before it replied", message);
        Assert.DoesNotContain("try again", message);
        Assert.Equal(message, CliPipe.ConnectionError(true, new IOException()));
        Assert.Equal(message, CliPipe.ConnectionError(true, new UnauthorizedAccessException()));
    }

    [Fact]
    public void ActionErrorsPreserveTheSpecificArgumentProblem()
    {
        Assert.StartsWith("Unknown action \"jump\".", CliText.ActionError("unknown action \"jump\""));
        Assert.StartsWith("\"zoom-in\" takes no argument.", CliText.ActionError("\"zoom-in\" takes no argument"));
    }
}
