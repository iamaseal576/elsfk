using System.Xml.Serialization;

namespace Elsfk.Core;

/// <summary>历史最高分记录（XML 序列化载体）。</summary>
public sealed class HighScoreRecord
{
    public int HighScore { get; set; }
    public DateTime AchievedAt { get; set; }
}

/// <summary>历史最高分的本地 XML 持久化：程序重启时自动读取。</summary>
public sealed class HighScoreStore
{
    private readonly string _path;

    public HighScoreStore(string path) => _path = path ?? throw new ArgumentNullException(nameof(path));

    /// <summary>读取记录；文件不存在或损坏时返回 0 分记录，不抛异常。</summary>
    public HighScoreRecord Load()
    {
        try
        {
            if (!File.Exists(_path))
                return new HighScoreRecord();
            using var stream = File.OpenRead(_path);
            return (HighScoreRecord?)new XmlSerializer(typeof(HighScoreRecord)).Deserialize(stream)
                   ?? new HighScoreRecord();
        }
        catch
        {
            return new HighScoreRecord();
        }
    }

    public void Save(HighScoreRecord record)
    {
        var serializer = new XmlSerializer(typeof(HighScoreRecord));
        using var stream = File.Create(_path);
        serializer.Serialize(stream, record);
    }

    /// <summary>若 <paramref name="score"/> 刷新纪录则写入并返回 true。</summary>
    public bool TryUpdate(int score)
    {
        var current = Load();
        if (score <= current.HighScore)
            return false;
        Save(new HighScoreRecord { HighScore = score, AchievedAt = DateTime.Now });
        return true;
    }
}
