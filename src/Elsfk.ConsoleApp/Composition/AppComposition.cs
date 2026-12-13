using Elsfk.Core;
using Elsfk.Core.Extensibility;
using Elsfk.Core.Extensibility.Composition;
using Elsfk.Core.Extensibility.Configuration;
using Elsfk.Core.Scores;
using Elsfk.Core.Storage;
using Elsfk.Data;

namespace Elsfk.ConsoleApp.Composition;

/// <summary>启动时组装好的服务集合，界面层只从这里取对象。</summary>
internal sealed class AppServices
{
    public AppServices(
        ElsfkConfiguration configuration,
        SwitchableSessionFactory sessions,
        ScoreService scores,
        ConsoleRenderer renderer,
        StorageLocation storage,
        string playerName,
        IReadOnlyList<string> startupNotices)
    {
        Configuration = configuration;
        Sessions = sessions;
        Scores = scores;
        Renderer = renderer;
        Storage = storage;
        PlayerName = playerName;
        StartupNotices = startupNotices;
    }

    /// <summary>玩家名（写入成绩与最高分）。</summary>
    public string PlayerName { get; }

    public ElsfkConfiguration Configuration { get; }

    public SwitchableSessionFactory Sessions { get; }

    public ScoreService Scores { get; }

    public ConsoleRenderer Renderer { get; }

    public StorageLocation Storage { get; }

    public IReadOnlyList<string> StartupNotices { get; }

    public IGameMode Mode => Sessions.Mode;

    /// <summary>开始界面提供的一行提示（配置警告 + 模式回退 + 最高分恢复提示）。</summary>
    public string? NoticeText
    {
        get
        {
            var parts = new List<string>();
            if (StartupNotices.Count > 0)
                parts.Add(string.Join("；", StartupNotices.Take(2)));
            if (!string.IsNullOrWhiteSpace(Scores.StartupWarning))
                parts.Add(Scores.StartupWarning!);
            return parts.Count == 0 ? null : string.Join("；", parts);
        }
    }

    /// <summary>循环切换到下一个模式；只影响下一局。</summary>
    public IGameMode SwitchMode() => Sessions.UseNext();
}

/// <summary>
/// 组合根（composition root）：唯一“知道所有具体类型”的地方。
/// 依赖关系用 <see cref="ServiceContainer"/> 表达，其余类只依赖接口。
/// </summary>
internal static class AppComposition
{
    public static AppServices Build(AppOptions options, out IReadOnlyList<string> notices)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));

        var startupNotices = new List<string>();

        var location = StoragePathResolver.Resolve(AppContext.BaseDirectory, options.DataDirectory);
        string configPath = ElsfkConfigurationLoader.ResolvePath(AppContext.BaseDirectory, options.ConfigPath);
        var configuration = ElsfkConfigurationLoader.Load(configPath);

        startupNotices.AddRange(configuration.Warnings);
        foreach (string unknown in options.UnknownArguments)
            startupNotices.Add($"忽略无法识别的参数 {unknown}");

        int seed = options.Seed ?? Environment.TickCount;
        var sessions = new SwitchableSessionFactory(configuration.Modes, new Random(seed));

        if (!string.IsNullOrWhiteSpace(options.ModeId) && !sessions.TryUse(options.ModeId))
        {
            startupNotices.Add($"没有模式 “{options.ModeId}”，已改用 {sessions.Mode.DisplayName}");
        }

        var container = new ServiceContainer()
            .RegisterInstance(configuration)
            .RegisterInstance(configuration.Modes)
            .RegisterInstance(location)
            .RegisterInstance(sessions)
            .RegisterFactory<IGameSessionFactory>(services => services.Resolve<SwitchableSessionFactory>())
            .RegisterFactory<HighScoreStore>(_ => new HighScoreStore(location.HighScorePath))
            .RegisterFactory<IScoreRepository>(_ => CreateRepository(location))
            .Register<ScoreService, ScoreService>()
            .Register<ConsoleRenderer, ConsoleRenderer>();

        var scores = container.Resolve<ScoreService>();
        var renderer = container.Resolve<ConsoleRenderer>();

        notices = startupNotices;
        return new AppServices(configuration, sessions, scores, renderer, location, options.PlayerName, startupNotices);
    }

    /// <summary>创建成绩仓储；连仓储对象都构造不出来时退化为内存仓储，保证游戏可玩。</summary>
    private static IScoreRepository CreateRepository(StorageLocation location)
    {
        try
        {
            return new SqliteScoreRepository(location.DatabasePath);
        }
        catch
        {
            return new InMemoryScoreRepository();
        }
    }
}
