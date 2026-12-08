using System.Text;

namespace Elsfk.Core.Scores;

/// <summary>
/// 把外部传入的成绩整理成可安全入库的值：
/// 负分归零、等级至少为 1、名称去掉控制字符并限长、时间统一转 UTC。
/// </summary>
internal static class ScoreRecordNormalizer
{
    public const int MaxPlayerNameLength = 24;

    public static GameRecord Normalize(GameRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var playedAt = record.PlayedAt == default ? DateTimeOffset.Now : record.PlayedAt;
        return record with
        {
            Id = Math.Max(0, record.Id),
            PlayerName = NormalizeName(record.PlayerName),
            Score = Math.Max(0, record.Score),
            Level = Math.Max(1, record.Level),
            Lines = Math.Max(0, record.Lines),
            DurationSeconds = Math.Max(0, record.DurationSeconds),
            PlayedAt = playedAt.ToUniversalTime()
        };
    }

    private static string NormalizeName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Player";

        var builder = new StringBuilder(name.Length);
        foreach (var ch in name.Trim())
        {
            if (!char.IsControl(ch))
                builder.Append(ch);
            if (builder.Length >= MaxPlayerNameLength)
                break;
        }

        var result = builder.ToString().Trim();
        return string.IsNullOrWhiteSpace(result) ? "Player" : result;
    }
}
