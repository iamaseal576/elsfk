namespace Elsfk.Core.Scores;

/// <summary>
/// 成绩仓储抽象。实现可以是 SQLite、内存，或测试替身；
/// 上层（<see cref="ScoreService"/>）不关心具体存储。
/// </summary>
public interface IScoreRepository
{
    /// <summary>创建目录、表、索引等。实现应可重复调用。</summary>
    void EnsureCreated();

    /// <summary>写入一局成绩并返回新记录的主键。</summary>
    long Add(GameRecord record);

    /// <summary>按“分数降序、时间升序、主键升序”返回前 <paramref name="count"/> 条记录。</summary>
    IReadOnlyList<GameRecord> GetTop(int count);

    /// <summary>返回历史最高分；没有记录时返回 0。</summary>
    int GetBestScore();

    /// <summary>返回记录总数。</summary>
    int Count();
}
