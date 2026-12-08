using Elsfk.Core;

namespace Elsfk.Core.Scores;

/// <summary>一局结束后的保存结果。</summary>
public sealed record ScoreSubmission(
    GameRecord Record,
    bool IsNewHighScore,
    bool XmlSaved,
    bool DatabaseSaved,
    int HighScore,
    string? Warning);

/// <summary>
/// 成绩应用服务：协调 XML 最高分与 SQLite 历史成绩。
/// 设计原则是“任何存储故障都不能中断游戏”：
/// XML 失败只影响最高分文件，数据库失败则自动降级到会话内存。
/// </summary>
public sealed class ScoreService
{
    private readonly HighScoreStore _highScoreStore;
    private readonly ResilientScoreRepository _scores;
    private readonly object _gate = new();

    public ScoreService(HighScoreStore highScoreStore, IScoreRepository scoreRepository)
    {
        _highScoreStore = highScoreStore ?? throw new ArgumentNullException(nameof(highScoreStore));
        _scores = new ResilientScoreRepository(
            scoreRepository ?? throw new ArgumentNullException(nameof(scoreRepository)));
        _scores.EnsureCreated();

        HighScore = _highScoreStore.Load().HighScore;
        RecoverHighScoreFromDatabase();
    }

    /// <summary>当前显示用的最高分。XML 不可用时仍可用数据库或本次会话成绩兜底。</summary>
    public int HighScore { get; private set; }

    /// <summary>数据库当前状态（正常或降级原因）。</summary>
    public ScoreStorageStatus StorageStatus => _scores.Status;

    /// <summary>启动阶段（例如从数据库恢复最高分）的提示。</summary>
    public string? StartupWarning { get; private set; }

    /// <summary>排行榜查询；数据库不可用时返回本次会话内的记录。</summary>
    public IReadOnlyList<GameRecord> GetLeaderboard(int count) => _scores.GetTop(count);

    /// <summary>历史总局数；数据库不可用时为本次会话局数。</summary>
    public int GetTotalGames() => _scores.Count();

    /// <summary>
    /// 保存一局成绩。该方法不抛异常；所有失败都通过返回值与 <see cref="ScoreSubmission.Warning"/> 报告。
    /// </summary>
    public ScoreSubmission Submit(GameRecord record)
    {
        var normalized = ScoreRecordNormalizer.Normalize(record);
        var warnings = new List<string>();

        lock (_gate)
        {
            var current = _highScoreStore.Load();
            HighScore = Math.Max(HighScore, current.HighScore);

            bool isNewHighScore = normalized.Score > current.HighScore;
            bool xmlSaved = true;
            if (isNewHighScore)
            {
                xmlSaved = _highScoreStore.TryUpdate(normalized.Score);
                if (!xmlSaved)
                    warnings.Add("最高分文件写入失败（可能只读或被占用）");
                HighScore = Math.Max(HighScore, normalized.Score);
            }

            bool databaseSaved;
            try
            {
                long id = _scores.Add(normalized);
                normalized = normalized with { Id = id };
                databaseSaved = _scores.Status.IsAvailable;
                if (!databaseSaved)
                    warnings.Add(Shorten(_scores.Status.Message) ?? "成绩数据库不可用，成绩仅保留在本次会话");
                else if (_scores.Status.HasWarning)
                    warnings.Add(Shorten(_scores.Status.Message)!);
            }
            catch (Exception ex)
            {
                databaseSaved = false;
                warnings.Add("成绩写入数据库失败：" + Shorten(ex.Message));
            }

            string? warning = warnings.Count == 0
                ? null
                : string.Join("；", warnings.Distinct(StringComparer.Ordinal));

            return new ScoreSubmission(
                normalized,
                isNewHighScore,
                xmlSaved,
                databaseSaved,
                HighScore,
                warning);
        }
    }

    private void RecoverHighScoreFromDatabase()
    {
        int databaseBest;
        try
        {
            databaseBest = _scores.GetBestScore();
        }
        catch
        {
            return;
        }

        if (databaseBest <= HighScore)
            return;

        HighScore = databaseBest;
        if (!_highScoreStore.TryUpdate(databaseBest))
            StartupWarning = "最高分已从数据库恢复，但 XML 写入失败。";
    }

    private static string? Shorten(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return null;

        const int maxLength = 80;
        message = message.Trim();
        return message.Length <= maxLength ? message : message[..maxLength] + "...";
    }
}
