namespace Elsfk.Core.Scores;

/// <summary>成绩存储层抛出的、带分类的异常。</summary>
public sealed class ScoreStorageException : Exception
{
    public ScoreStorageException(ScoreStorageFailure failure, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
    }

    public ScoreStorageFailure Failure { get; }
}

/// <summary>
/// 可选诊断接口：实现可在初始化成功后仍携带一条提示，
/// 例如“数据库损坏，已自动备份并重建”。
/// </summary>
public interface IStorageDiagnostics
{
    string? DiagnosticMessage { get; }
}
