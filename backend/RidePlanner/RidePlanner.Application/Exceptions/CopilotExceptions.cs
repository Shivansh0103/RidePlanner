namespace RidePlanner.Application.Exceptions;

public sealed class CopilotInvalidOutputException : Exception
{
    public IDictionary<string, string[]> Errors { get; }

    public CopilotInvalidOutputException(
        string message,
        IDictionary<string, string[]>? errors = null)
        : base(message)
    {
        Errors = errors ?? new Dictionary<string, string[]>();
    }
}

public sealed class CopilotRateLimitException : Exception
{
    public int? RetryAfterSeconds { get; }

    public CopilotRateLimitException(
        string message,
        int? retryAfterSeconds = null)
        : base(message)
    {
        RetryAfterSeconds = retryAfterSeconds;
    }
}

public sealed class CopilotUnavailableException : Exception
{
    public CopilotUnavailableException(string message)
        : base(message)
    {
    }
}

public sealed class CopilotTimeoutException : Exception
{
    public CopilotTimeoutException(string message)
        : base(message)
    {
    }
}
