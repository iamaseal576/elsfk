using System.Xml;
using System.Xml.Serialization;

namespace Elsfk.Core;

/// <summary>历史最高分记录（XML 序列化载体）。</summary>
public sealed class HighScoreRecord
{
    public int HighScore { get; set; }
    public DateTime AchievedAt { get; set; }
}

/// <summary>
/// 历史最高分的本地 XML 持久化：程序重启时自动读取。
/// 所有公开方法都不抛异常：文件缺失/损坏/被占用/目录只读时返回安全默认值或 false，
/// 由上层决定是否提示用户。
/// </summary>
public sealed class HighScoreStore
{
    private const int WriteRetryCount = 3;
    private readonly string _path;
    private readonly object _gate = new();

    public HighScoreStore(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("最高分文件路径不能为空。", nameof(path));
        _path = Path.GetFullPath(path);
    }

    /// <summary>最高分文件的绝对路径（用于日志和界面提示）。</summary>
    public string FilePath => _path;

    /// <summary>读取记录；文件不存在、损坏或被占用时返回 0 分记录，不抛异常。</summary>
    public HighScoreRecord Load()
    {
        lock (_gate)
            return LoadCore();
    }

    /// <summary>
    /// 保存记录。采用“临时文件 + 原子替换”，避免写到一半留下半个 XML。
    /// 返回 false 表示目录只读、文件被占用或序列化失败，调用方应继续运行。
    /// </summary>
    public bool Save(HighScoreRecord record)
    {
        if (record is null)
            return false;

        lock (_gate)
        {
            string? tempPath = null;
            try
            {
                string? directory = System.IO.Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var safeRecord = new HighScoreRecord
                {
                    HighScore = Math.Max(0, record.HighScore),
                    AchievedAt = record.AchievedAt == default ? DateTime.Now : record.AchievedAt
                };

                using var buffer = new MemoryStream();
                new XmlSerializer(typeof(HighScoreRecord)).Serialize(buffer, safeRecord);

                tempPath = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                string temp = tempPath;
                File.WriteAllBytes(temp, buffer.ToArray());

                for (int attempt = 0; attempt < WriteRetryCount; attempt++)
                {
                    try
                    {
                        File.Move(temp, _path, overwrite: true);
                        tempPath = null;
                        return true;
                    }
                    catch (IOException) when (attempt < WriteRetryCount - 1)
                    {
                        Thread.Sleep(20 * (attempt + 1));
                    }
                }
            }
            catch
            {
                // 目录只读、文件被占用、权限不足等：交由调用方降级处理。
            }
            finally
            {
                if (tempPath is not null)
                {
                    try { File.Delete(tempPath); } catch { /* 清理失败不影响主流程 */ }
                }
            }

            return false;
        }
    }

    /// <summary>
    /// 若 <paramref name="score"/> 刷新纪录则写入并返回 true。
    /// 文件损坏时会先尽力备份原文件，再写入新纪录。
    /// </summary>
    public bool TryUpdate(int score)
    {
        lock (_gate)
        {
            var current = LoadCore();
            if (score <= current.HighScore)
                return false;
            return SaveCore(new HighScoreRecord { HighScore = score, AchievedAt = DateTime.Now });
        }
    }

    private HighScoreRecord LoadCore()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (!File.Exists(_path))
                    return new HighScoreRecord();

                using var stream = new FileStream(
                    _path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var record = (HighScoreRecord?)new XmlSerializer(typeof(HighScoreRecord)).Deserialize(stream);
                if (record is null)
                    return new HighScoreRecord();
                if (record.HighScore < 0)
                    record.HighScore = 0;
                return record;
            }
            catch (IOException) when (attempt == 0)
            {
                Thread.Sleep(20);
            }
            catch (Exception ex) when (IsCorruptXml(ex))
            {
                QuarantineCorruptFile();
                return new HighScoreRecord();
            }
            catch
            {
                return new HighScoreRecord();
            }
        }

        return new HighScoreRecord();
    }

    private bool SaveCore(HighScoreRecord record)
    {
        // 已在锁内调用；Save 会重新进入同一把锁（C# lock 可重入）。
        return Save(record);
    }

    private static bool IsCorruptXml(Exception ex)
    {
        if (ex is XmlException)
            return true;
        if (ex is InvalidOperationException)
            return ex.InnerException is XmlException || ex.Message.Contains("XML", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private void QuarantineCorruptFile()
    {
        try
        {
            string backup = $"{_path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss-fff}";
            File.Move(_path, backup, overwrite: false);
        }
        catch
        {
            // 备份失败也无妨：下次 Save 会尝试覆盖；绝不能因此让游戏崩溃。
        }
    }
}
