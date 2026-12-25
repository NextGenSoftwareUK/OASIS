using System;
using NextGenSoftware.Logging;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;

/// <summary>A node's plain answer that it refused a transaction in its preflight check, so it never sent it.</summary>
public static class SolanaPreflight
{
    /// <summary>Starts the message of such a refusal.</summary>
    public const string RejectedBeforeSending = "Rejected before sending: ";

    private const int PreflightFailureCode = -32002;

    /// <summary>True only for an answer from the node with its preflight error code. No answer, or "already processed"
    /// (the transaction has landed), proves nothing.</summary>
    public static bool IsRejection(bool answered, int serverErrorCode, string reason)
        => answered && serverErrorCode == PreflightFailureCode
           && reason?.Contains("already been processed", StringComparison.OrdinalIgnoreCase) != true
           && reason?.Contains("AlreadyProcessed", StringComparison.OrdinalIgnoreCase) != true;

    /// <summary>Raises an alert when the refusal is that the server's wallet cannot pay.</summary>
    public static void AlertIfWalletTooLow(string wallet, string reason)
    {
        if (reason != null && (reason.Contains("insufficient", StringComparison.OrdinalIgnoreCase)
                               || reason.Contains("debit an account", StringComparison.OrdinalIgnoreCase)))
            LoggingManager.Log($"ALERT: the server wallet {wallet} is too low to mint. Top it up. The node answered: {reason}", LogType.Error);
    }
}
