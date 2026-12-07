using FluentAssertions;
using NextGenSoftware.ErrorHandling;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Common.UnitTests;

// The handling behaviour and events are static, so these tests share one class and restore what they change.
public class OASISErrorHandlingTests : IDisposable
{
    private readonly ErrorHandlingBehaviour _errors = OASISErrorHandling.ErrorHandlingBehaviour;
    private readonly WarningHandlingBehaviour _warnings = OASISErrorHandling.WarningHandlingBehaviour;

    public void Dispose()
    {
        OASISErrorHandling.ErrorHandlingBehaviour = _errors;
        OASISErrorHandling.WarningHandlingBehaviour = _warnings;
    }

    [Fact]
    public void An_error_marks_the_result_failed_and_keeps_the_details()
    {
        var cause = new InvalidOperationException("boom");
        var result = new OASISResult<string> { IsSaved = true, IsLoaded = true };

        OASISErrorHandling.HandleError(ref result, "failed", "disk full", cause);

        result.IsError.Should().BeTrue();
        result.IsSaved.Should().BeFalse();
        result.IsLoaded.Should().BeFalse();
        result.ErrorCount.Should().Be(1);
        result.Message.Should().Be("failed");
        result.DetailedMessage.Should().Be("disk full");
        result.Exception.Should().BeSameAs(cause);
    }

    [Fact]
    public void An_inner_result_without_a_warning_does_not_clear_an_existing_warning()
    {
        var result = new OASISResult<string> { IsWarning = true, WarningCount = 1 };
        var inner = new OASISResult<int>();
        inner.InnerMessages.Add("inner detail");

        OASISErrorHandling.HandleError(ref result, "failed", false, inner);

        result.IsWarning.Should().BeTrue();
        result.WarningCount.Should().Be(1);
        result.InnerMessages.Should().Contain("inner detail");
    }

    [Fact]
    public void A_warning_is_recorded_without_failing_the_result()
    {
        var result = new OASISResult<string>();

        OASISErrorHandling.HandleWarning(ref result, "careful");

        result.IsWarning.Should().BeTrue();
        result.IsError.Should().BeFalse();
        result.WarningCount.Should().Be(1);
        result.Message.Should().Be("careful");
        result.InnerMessages.Should().Equal("careful");
    }

    [Fact]
    public void A_warning_handler_not_an_error_handler_stops_the_warning_from_throwing()
    {
        OASISErrorHandling.WarningHandlingBehaviour =
            WarningHandlingBehaviour.OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent;
        var result = new OASISResult<string>();
        var seen = new List<string>();
        OASISErrorHandling.Warning handler = (_, e) => seen.Add(e.Reason);
        OASISErrorHandling.OnWarning += handler;
        try
        {
            OASISErrorHandling.HandleWarning(ref result, "handled", throwException: true);
        }
        finally
        {
            OASISErrorHandling.OnWarning -= handler;
        }

        seen.Should().Equal("handled");
    }

    [Fact]
    public void An_unhandled_error_throws_when_asked_to()
    {
        OASISErrorHandling.ErrorHandlingBehaviour = ErrorHandlingBehaviour.AlwaysThrowExceptionOnError;

        var act = () => OASISErrorHandling.HandleError("fatal", throwException: true);

        act.Should().Throw<Exception>().WithMessage("*fatal*");
    }

    [Theory]
    [InlineData("own message", null, false, "own message")]
    [InlineData("", null, false, "No result returned.")]
    [InlineData("", "value", false, "Operation Successful")]
    [InlineData("", "value", true, "Unknown error occured")]
    public void ProcessMessage_describes_the_result(string message, string? value, bool isError, string expected)
    {
        var result = new OASISResult<string?> { Message = message, Result = value, IsError = isError };

        OASISErrorHandling.ProcessMessage(result).Should().Be(expected);
    }
}
