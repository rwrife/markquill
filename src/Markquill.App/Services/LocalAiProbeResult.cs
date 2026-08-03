namespace Markquill.App.Services;

public sealed class LocalAiProbeResult
{
    private LocalAiProbeResult(bool isSuccess, string message)
    {
        IsSuccess = isSuccess;
        Message = message;
    }

    public bool IsSuccess { get; }

    public string Message { get; }

    public static LocalAiProbeResult Success(string message) => new(true, message);

    public static LocalAiProbeResult Failure(string message) => new(false, message);
}
