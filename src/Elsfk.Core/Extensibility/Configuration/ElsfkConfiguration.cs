namespace Elsfk.Core.Extensibility.Configuration;

/// <summary>
/// 配置加载结果：方块库 + 模式目录 + 警告列表。
/// 该对象创建后不可变，可以直接在多个线程/多个游戏状态之间共享。
/// </summary>
public sealed class ElsfkConfiguration
{
    private static readonly Lazy<ElsfkConfiguration> BuiltInLazy =
        new(() => new ConfigurationBuilder().Build("内置默认配置", loadedFromFile: false));

    internal ElsfkConfiguration(
        IPieceCatalog pieces,
        GameModeCatalog modes,
        IReadOnlyList<string> warnings,
        string sourceDescription,
        bool loadedFromFile)
    {
        Pieces = pieces ?? throw new ArgumentNullException(nameof(pieces));
        Modes = modes ?? throw new ArgumentNullException(nameof(modes));
        Warnings = warnings ?? Array.Empty<string>();
        SourceDescription = sourceDescription;
        LoadedFromFile = loadedFromFile;
    }

    /// <summary>包含全部已加载形状的方块库（各模式可以只取其中一部分）。</summary>
    public IPieceCatalog Pieces { get; }

    /// <summary>可用模式，至少包含经典模式。</summary>
    public GameModeCatalog Modes { get; }

    /// <summary>加载过程中被跳过/纠正的配置问题，按发现顺序排列，供界面提示。</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>配置来源描述（文件路径或“内置默认配置”），显示在开始界面便于排查。</summary>
    public string SourceDescription { get; }

    /// <summary>是否真的读到了配置文件；false 表示用的内置默认值。</summary>
    public bool LoadedFromFile { get; }

    /// <summary>是否完全没有问题（没有警告）。</summary>
    public bool IsClean => Warnings.Count == 0;

    /// <summary>不依赖任何文件的内置配置：与改造前的行为完全一致。</summary>
    public static ElsfkConfiguration BuiltIn => BuiltInLazy.Value;

    /// <summary>开始界面用的一行摘要，例如 <c>config · 3 个模式 · 8 种方块</c>。</summary>
    public string Summary =>
        $"{ShortSource} · {Modes.Modes.Count} 个模式 · {Pieces.Shapes.Count} 种方块";

    /// <summary>配置来源的短名字（目录名/文件名），完整路径在 <see cref="SourceDescription"/> 与排行榜页里显示。</summary>
    public string ShortSource
    {
        get
        {
            if (!LoadedFromFile)
                return "内置默认配置";

            string trimmed = SourceDescription.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string leaf = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(leaf) ? SourceDescription : leaf;
        }
    }
}
