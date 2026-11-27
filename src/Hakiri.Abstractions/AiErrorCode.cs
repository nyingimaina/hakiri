namespace Hakiri.Ai;

/// <summary>Stable error categories every runtime maps its failures onto.</summary>
public enum AiErrorCode
{
    Unknown,
    InvalidRequest,
    Unauthorized,
    Forbidden,
    NotFound,
    RateLimited,
    Timeout,
    Cancelled,
    Unavailable,
    Stalled,
    BudgetExceeded,
    UnsupportedOutput,
    ToolDenied,
    PolicyDenied,
    ProviderError,
}
