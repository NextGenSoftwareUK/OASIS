// Reports a failure and a warning through OASISErrorHandling, as a manager does, and checks what the caller sees.
// Exit codes: 0 passed, 1 failed.
using NextGenSoftware.OASIS.Common;

var result = new OASISResult<int>(42);
OASISErrorHandling.HandleWarning(ref result, "slow provider");
var warned = !result.IsError && result.IsWarning && result.WarningCount == 1;

var cause = new TimeoutException("no reply");
OASISErrorHandling.HandleError(ref result, "load failed", cause);
var failed = result.IsError && result.ErrorCount == 1 && result.Message == "load failed" && result.Exception == cause
    && result.InnerMessages.Contains("load failed");

Console.WriteLine($"[{(warned ? "PASS" : "FAIL")}] a warning is counted without becoming an error");
Console.WriteLine($"[{(failed ? "PASS" : "FAIL")}] an error carries its message, exception and count");
return warned && failed ? 0 : 1;
