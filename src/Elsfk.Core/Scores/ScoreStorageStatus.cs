namespace Elsfk.Core.Scores;

/// <summary>成绩存储失败的大类，便于界面给出可理解的提示。</summary>
public enum ScoreStorageFailure
{
    None = 0,
    Unavailable,
    Corrupt,
    Busy,
    ReadOnly,
    InvalidData,
    Unknown
}

/// <summary>成绩存储的当前状态。即使降级，游戏本身仍应继续运行。</summary>
public sealed record ScoreStorageStatus(
    bool IsAvailable,
    ScoreStorageFailure Failure = ScoreStorageFailure.None,
    string? Message = null)
{
    public bool HasWarning => !string.IsNullOrWhiteSpace(Message);

    public static ScoreStorageStatus Available(string? message = null) =>
        new(true, ScoreStorageFailure.None, message);

    public static ScoreStorageStatus Degraded(ScoreStorageFailure failure, string message) =>
        new(false, failure, message);
}
