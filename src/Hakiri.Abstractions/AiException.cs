namespace Hakiri.Ai;

public sealed class AiException : Exception
{
    public AiException(AiErrorCode code, string message, Exception? inner = null) : base(message, inner) => Code = code;

    public AiErrorCode Code { get; }

    public static AiException FromHttp(int status, string message) => new(status switch
    {
        401 => AiErrorCode.Unauthorized,
        403 => AiErrorCode.Forbidden,
        404 => AiErrorCode.NotFound,
        429 => AiErrorCode.RateLimited,
        >= 500 => AiErrorCode.Unavailable,
        _ => AiErrorCode.ProviderError,
    }, message);
}
