namespace Elsfk.Data;

/// <summary>
/// 数据库结构定义。当前版本为 1。
/// 所有字段都带 CHECK 约束，即使绕过应用层直接写库，也不会出现负分等非法数据。
/// </summary>
internal static class ScoreDatabaseSchema
{
    public const int Version = 1;

    public const string CreateSql = """
        CREATE TABLE IF NOT EXISTS game_records (
            id               INTEGER PRIMARY KEY AUTOINCREMENT,
            player_name      TEXT    NOT NULL,
            score            INTEGER NOT NULL CHECK (score >= 0),
            level            INTEGER NOT NULL CHECK (level >= 1),
            lines            INTEGER NOT NULL CHECK (lines >= 0),
            duration_seconds INTEGER NOT NULL CHECK (duration_seconds >= 0),
            played_at_utc    TEXT    NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_game_records_ranking
            ON game_records (score DESC, played_at_utc ASC, id ASC);
        """;
}
