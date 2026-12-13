using Elsfk.Core;
using Elsfk.Core.Extensibility;
using Elsfk.Core.Extensibility.Composition;
using Elsfk.Core.Extensibility.Configuration;
using Elsfk.TestSupport;
using Xunit;

namespace Elsfk.Core.Tests;

/// <summary>
/// “可扩展架构”测试：形状/计分/等级曲线/模式四个扩展点，配置文件加载与降级，
/// 以及依赖注入容器。重点覆盖两条线：
/// 1. 经典行为必须与改造前完全一致（守住旧功能）；
/// 2. 配置写错、引用不存在、尺寸越界时只降级不崩溃。
/// </summary>
public class ExtensibilityTests : IDisposable
{
    private readonly TestDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    /// <summary>含一个五格方块 P 与一个自定义模式的完整配置。</summary>
    private const string PentominoJson = """
    {
      "version": 1,
      "shapes": [
        { "id": 8, "name": "P", "boxSize": 3, "color": "Cyan",
          "cells": [[0, 0], [1, 0], [0, 1], [1, 1], [0, 2]] }
      ],
      "scoring": [
        { "id": "penta", "name": "五格奖励", "type": "table", "perLine": 120,
          "table": { "1": 120, "2": 360, "4": 1200 } }
      ],
      "levels": [
        { "id": "penta-speed", "name": "五格加速", "linesPerLevel": 8,
          "baseIntervalMs": 700, "intervalStepMs": 80, "minIntervalMs": 90 }
      ],
      "modes": [
        { "id": "pentomino", "name": "五格方块", "shapes": ["I", "O", "T", "S", "Z", "J", "L", "P"],
          "scoring": "penta", "levels": "penta-speed" }
      ]
    }
    """;

    // ---------------- 形状与方块库 ----------------

    [Fact]
    public void ClassicCatalog_MatchesLegacyShapeTableExactly()
    {
        // 改造前 Piece.GetCells 是唯一形状来源；改造后必须逐旋转态一致，否则旧测试会变得不可信。
        foreach (var type in PieceCatalog.ClassicTypes)
        {
            var shape = PieceCatalog.Classic.Get((int)type);
            Assert.Equal(Piece.BoxSize(type), shape.BoxSize);
            Assert.Equal(type.ToString(), shape.Name);

            for (int rotation = 0; rotation < 4; rotation++)
            {
                var legacy = Piece.GetCells(type, rotation);
                var actual = shape.CellsAt(rotation);
                Assert.Equal(legacy.Count, actual.Count);
                for (int i = 0; i < legacy.Count; i++)
                    Assert.Equal(legacy[i], actual[i]);
            }
        }

        Assert.Equal(7, PieceCatalog.Classic.Shapes.Count);
    }

    [Fact]
    public void CustomShape_ComputesFourRotationsInsideBox()
    {
        var shape = PieceShape.Create(8, "P", 3, new[]
        {
            new Cell(0, 0), new Cell(1, 0), new Cell(0, 1), new Cell(1, 1), new Cell(0, 2)
        });

        Assert.Equal(5, shape.CellCount);
        for (int rotation = 0; rotation < 4; rotation++)
        {
            var cells = shape.CellsAt(rotation);
            Assert.Equal(5, cells.Count);
            foreach (var cell in cells)
            {
                Assert.True(cell.X >= 0 && cell.X < 3);
                Assert.True(cell.Y >= 0 && cell.Y < 3);
            }
        }

        // 顺时针 90° 后，原来 (0,2) 的格子会转到 (0,0)，(1,0) 转到 (2,1)。
        Assert.Contains(new Cell(0, 0), shape.CellsAt(1));
        Assert.Contains(new Cell(2, 1), shape.CellsAt(1));

        // 转 4 次回到原状；负角度与 0 等价。
        Assert.Equal(shape.CellsAt(0).Count, shape.CellsAt(4).Count);
        Assert.Equal(shape.CellsAt(0)[0], shape.CellsAt(-4)[0]);
    }

    [Fact]
    public void ShapeCreate_RejectsCellOutsideBox()
    {
        var ex = Assert.Throws<ArgumentException>(() => PieceShape.Create(30, "Bad", 2, new[]
        {
            new Cell(0, 0), new Cell(2, 2)
        }));
        Assert.Contains("超出", ex.Message);
    }

    [Fact]
    public void ShapeCreate_RejectsDuplicateCellsAndEmptyName()
    {
        Assert.Throws<ArgumentException>(() => PieceShape.Create(31, "Dup", 2, new[]
        {
            new Cell(0, 0), new Cell(0, 0)
        }));

        Assert.Throws<ArgumentException>(() => PieceShape.Create(32, "   ", 2, new[]
        {
            new Cell(0, 0)
        }));
    }

    [Fact]
    public void PieceCatalog_RejectsDuplicateIdAndDuplicateName()
    {
        var a = PieceShape.Create(40, "A", 2, new[] { new Cell(0, 0), new Cell(1, 0) });
        var b = PieceShape.Create(41, "B", 2, new[] { new Cell(0, 0), new Cell(0, 1) });
        var duplicateId = PieceShape.Create(40, "C", 2, new[] { new Cell(0, 0), new Cell(1, 1) });
        var duplicateName = PieceShape.Create(42, "a", 2, new[] { new Cell(0, 0), new Cell(1, 1) });

        Assert.Throws<ArgumentException>(() => new PieceCatalog(new[] { a, b, duplicateId }));
        Assert.Throws<ArgumentException>(() => new PieceCatalog(new[] { a, b, duplicateName }));
    }

    // ---------------- 计分与等级曲线 ----------------

    [Fact]
    public void ClassicScoring_IsExactlyHundredTimesLines()
    {
        for (int lines = 0; lines <= 4; lines++)
            Assert.Equal(100 * lines, ScoringRules.Classic.ScoreFor(lines, 1, lines));

        Assert.Equal(0, ScoringRules.Classic.ScoreFor(-3, 5, 100));
    }

    [Fact]
    public void TableScoring_UsesTableThenFallsBackToPerLine()
    {
        var rule = new TableScoringRule(new Dictionary<int, int> { [1] = 100, [2] = 300, [4] = 800 });

        Assert.Equal(0, rule.ScoreFor(0, 1, 0));
        Assert.Equal(100, rule.ScoreFor(1, 1, 1));
        Assert.Equal(300, rule.ScoreFor(2, 2, 3));
        Assert.Equal(800, rule.ScoreFor(4, 3, 7));
        Assert.Equal(500, rule.ScoreFor(5, 3, 12));   // 表里没有 5 行 → 100×5
        Assert.Equal(0, rule.ScoreFor(-1, 1, 0));
    }

    [Fact]
    public void ClassicLevelCurve_MatchesOriginalFormulaForAllLevels()
    {
        for (int level = 1; level <= 40; level++)
        {
            int expected = Math.Max(60, 800 - (level - 1) * 70);
            Assert.Equal(expected, LevelCurves.Classic.DropIntervalMs(level));
        }

        Assert.Equal(1, LevelCurves.Classic.LevelFor(0));
        Assert.Equal(1, LevelCurves.Classic.LevelFor(9));
        Assert.Equal(2, LevelCurves.Classic.LevelFor(10));
        Assert.Equal(3, LevelCurves.Classic.LevelFor(25));
    }

    // ---------------- 配置加载 ----------------

    [Fact]
    public void Config_AddsCustomShapeScoringLevelsAndMode()
    {
        var configuration = ElsfkConfigurationLoader.FromJson(PentominoJson);

        Assert.True(configuration.LoadedFromFile);
        Assert.True(configuration.IsClean);

        var pentomino = configuration.Pieces.FindByName("P");
        Assert.NotNull(pentomino);
        Assert.Equal(8, pentomino!.Id);
        Assert.Equal(5, pentomino.CellCount);

        var mode = configuration.Modes.Find("pentomino");
        Assert.NotNull(mode);
        Assert.Equal(8, mode!.Pieces.Shapes.Count);
        Assert.Equal("penta", mode.Scoring.Id);
        Assert.Equal("penta-speed", mode.Levels.Id);

        // 经典模式依然存在，且只包含 7 种经典方块。
        var classic = configuration.Modes.Find("classic");
        Assert.NotNull(classic);
        Assert.Equal(7, classic!.Pieces.Shapes.Count);
    }

    [Fact]
    public void Config_BrokenJson_FallsBackToBuiltInClassicWithWarning()
    {
        var configuration = ElsfkConfigurationLoader.FromJson("{ \"shapes\": [ oops ");

        Assert.False(configuration.LoadedFromFile);
        Assert.True(configuration.Warnings.Count > 0);
        Assert.NotNull(configuration.Modes.Find("classic"));
        Assert.Equal(12, configuration.Modes.Default.Columns);
        Assert.Equal(16, configuration.Modes.Default.Rows);
    }

    [Fact]
    public void Config_ShapeOutsideBox_IsSkippedButOtherEntriesStillLoad()
    {
        const string json = """
        {
          "shapes": [
            { "id": 20, "name": "Q", "boxSize": 2, "cells": [[0, 0], [1, 0], [1, 1]] },
            { "id": 21, "name": "Bad", "boxSize": 2, "cells": [[5, 5]] }
          ],
          "modes": [
            { "id": "q-mode", "shapes": ["I", "Q"], "scoring": "classic", "levels": "classic" }
          ]
        }
        """;

        var configuration = ElsfkConfigurationLoader.FromJson(json);

        Assert.NotNull(configuration.Pieces.FindByName("Q"));
        Assert.Null(configuration.Pieces.FindByName("Bad"));
        Assert.True(configuration.Warnings.Count > 0);

        var mode = configuration.Modes.Find("q-mode");
        Assert.NotNull(mode);
        Assert.Equal(2, mode!.Pieces.Shapes.Count);
    }

    [Fact]
    public void Config_UnknownReferences_FallBackToClassicWithWarnings()
    {
        const string json = """
        {
          "modes": [
            { "id": "weird", "shapes": ["I", "NoSuchShape"], "scoring": "no-such-rule", "levels": "no-such-curve" }
          ]
        }
        """;

        var configuration = ElsfkConfigurationLoader.FromJson(json);
        var mode = configuration.Modes.Get("weird");

        Assert.Equal(1, mode.Pieces.Shapes.Count);      // 只剩下真实存在的 I
        Assert.Equal("classic", mode.Scoring.Id);        // 计分退回经典
        Assert.Equal("classic", mode.Levels.Id);         // 速度退回经典
        Assert.True(configuration.Warnings.Count >= 3);  // 形状 / 计分 / 曲线各一条
    }

    [Fact]
    public void Config_OutOfRangeBoardSize_IsClampedWithWarning()
    {
        const string json = """
        {
          "modes": [
            { "id": "huge", "columns": 999, "rows": 1 },
            { "id": "tiny", "columns": 1, "rows": 1 }
          ]
        }
        """;

        var configuration = ElsfkConfigurationLoader.FromJson(json);

        Assert.Equal(GameMode.MaxColumns, configuration.Modes.Get("huge").Columns);
        Assert.Equal(GameMode.MinRows, configuration.Modes.Get("huge").Rows);
        Assert.Equal(GameMode.MinColumns, configuration.Modes.Get("tiny").Columns);
        Assert.Equal(GameMode.MinRows, configuration.Modes.Get("tiny").Rows);
        Assert.True(configuration.Warnings.Count > 0);
    }

    [Fact]
    public void Config_DuplicateShapeName_ReplacesOlderDefinition()
    {
        const string json = """
        {
          "shapes": [
            { "id": 50, "name": "X", "boxSize": 2, "cells": [[0, 0], [1, 0]] },
            { "id": 51, "name": "X", "boxSize": 3, "cells": [[0, 0], [1, 0], [2, 0]] }
          ]
        }
        """;

        var configuration = ElsfkConfigurationLoader.FromJson(json);

        Assert.Null(configuration.Pieces.Find(50));
        var shape = configuration.Pieces.FindByName("X");
        Assert.NotNull(shape);
        Assert.Equal(3, shape!.CellCount);
        Assert.True(configuration.Warnings.Count > 0);
    }

    [Fact]
    public void Config_DirectoryLayer_BasePlusExtensionsAreMergedInFileOrder()
    {
        Directory.CreateDirectory(_directory.DirectoryPath);
        string extensionDirectory = Path.Combine(_directory.DirectoryPath, "extensions");
        Directory.CreateDirectory(extensionDirectory);

        File.WriteAllText(Path.Combine(_directory.DirectoryPath, "elsfk.config.json"), """
        {
          "shapes": [ { "id": 60, "name": "A", "boxSize": 2, "cells": [[0, 0], [1, 0], [0, 1]] } ],
          "modes": [ { "id": "base-mode", "shapes": ["I", "A"] } ]
        }
        """);

        File.WriteAllText(Path.Combine(extensionDirectory, "10-alpha.json"), """
        {
          "shapes": [ { "id": 61, "name": "B", "boxSize": 2, "cells": [[0, 0], [0, 1], [1, 1]] } ],
          "modes": [ { "id": "alpha", "shapes": ["A", "B"] } ]
        }
        """);

        File.WriteAllText(Path.Combine(extensionDirectory, "20-beta.json"), """
        {
          "shapes": [ { "id": 62, "name": "C", "boxSize": 2, "cells": [[0, 0], [1, 0], [1, 1]] } ],
          "modes": [ { "id": "beta", "shapes": ["C"] } ]
        }
        """);

        // 故意放一个坏文件：必须只跳过它，前面的层继续有效。
        File.WriteAllText(Path.Combine(extensionDirectory, "30-broken.json"), "{ \"shapes\": [ oops ");

        var configuration = ElsfkConfigurationLoader.Load(_directory.DirectoryPath);

        Assert.True(configuration.LoadedFromFile);
        Assert.NotNull(configuration.Modes.Find("base-mode"));
        Assert.Equal(2, configuration.Modes.Get("alpha").Pieces.Shapes.Count);
        Assert.Equal(1, configuration.Modes.Get("beta").Pieces.Shapes.Count);
        Assert.NotNull(configuration.Pieces.FindByName("A"));
        Assert.NotNull(configuration.Pieces.FindByName("B"));
        Assert.NotNull(configuration.Pieces.FindByName("C"));
        Assert.Contains("30-broken.json", string.Join("；", configuration.Warnings));
    }

    [Fact]
    public void Config_MissingDirectory_FallsBackToBuiltIn()
    {
        var configuration = ElsfkConfigurationLoader.Load(Path.Combine(_directory.DirectoryPath, "no-such-dir"));

        Assert.False(configuration.LoadedFromFile);
        Assert.True(configuration.Warnings.Count > 0);
        Assert.Equal(7, configuration.Modes.Default.Pieces.Shapes.Count);
    }

    [Fact]
    public void Config_JsonWithCommentsAndTrailingCommas_IsAccepted()
    {
        const string json = """
        {
          // 注释：允许，方便手写配置
          "shapes": [
            { "id": 70, "name": "Z2", "boxSize": 2, "cells": [[0, 0], [0, 1], [1, 1]], },
          ],
        }
        """;

        var configuration = ElsfkConfigurationLoader.FromJson(json);

        Assert.True(configuration.LoadedFromFile);
        Assert.NotNull(configuration.Pieces.FindByName("Z2"));
        Assert.True(configuration.IsClean);
    }

    // ---------------- 游戏状态接入模式 ----------------

    [Fact]
    public void DefaultConstructor_RemainsClassicMode()
    {
        var game = new GameState();

        Assert.Equal(12, game.BoardColumns);
        Assert.Equal(16, game.BoardRows);
        Assert.Equal("classic", game.Mode.Id);
        Assert.Equal(0, game.Score);
        Assert.Equal(1, game.Level);
        Assert.Equal(800, game.DropIntervalMs);
    }

    [Fact]
    public void CustomMode_DrivesBoardSizeScoringAndSpeed()
    {
        var mode = new GameMode(
            "cut", "裁剪 10×20", 10, 20,
            PieceCatalog.Classic,
            new TableScoringRule(new Dictionary<int, int> { [1] = 250 }),
            new LevelCurve(linesPerLevel: 5, baseIntervalMs: 500, intervalStepMs: 50, minIntervalMs: 100, id: "cut"));

        var game = new GameState(mode, new FixedShapeSource(mode.Pieces, "O", "I"));

        Assert.Equal(10, game.BoardColumns);
        Assert.Equal(20, game.BoardRows);
        Assert.Equal(500, game.DropIntervalMs);

        // 自定义棋盘宽度：最左列不能再左移。
        game.ForcePosition(PieceType.O, 0, 0, 5);
        Assert.False(game.MoveLeft());
        game.ForcePosition(PieceType.O, 0, 8, 5);
        Assert.False(game.MoveRight());

        // 自定义阶梯计分：消 1 行 = 250 分。
        for (int x = 0; x < game.BoardColumns; x++)
            if (x != 4 && x != 5)
                game.SetCell(x, game.BoardRows - 1, PieceType.I);
        game.ForcePosition(PieceType.O, 0, 4, game.BoardRows - 2);
        game.Tick();

        Assert.Equal(250, game.Score);
        Assert.Equal(1, game.Lines);
    }

    [Fact]
    public void CustomShape_CanLockIntoBoardAndClearLine()
    {
        // 自定义 2×2 方块（编号 80），验证“非经典形状”也能正常锁定、消行、计分。
        var square = PieceShape.Create(80, "SQ", 2, new[]
        {
            new Cell(0, 0), new Cell(1, 0), new Cell(0, 1), new Cell(1, 1)
        });

        var game = new GameState(GameModes.Classic, new FixedShapeSource(GameModes.Classic.Pieces, "I"));
        for (int x = 0; x < GameState.Columns; x++)
            if (x != 4 && x != 5)
                game.SetCell(x, GameState.Rows - 1, PieceType.I);

        game.ForceShape(square, 0, 4, GameState.Rows - 2);
        Assert.Equal(80, game.CurrentShapeId);

        game.Tick(); // 到底锁定 → 消 1 行

        Assert.Equal(1, game.Lines);
        Assert.Equal(100, game.Score);                 // 经典模式仍是 100×k
        Assert.Equal(80, game[4, GameState.Rows - 1]); // 上方那半格随消行整体下移
        Assert.Equal(0, game[GameState.Columns - 1, GameState.Rows - 1]);
    }

    [Fact]
    public void Clone_PreservesModeAndStaysIndependent()
    {
        var mode = ElsfkConfigurationLoader.FromJson(PentominoJson).Modes.Get("pentomino");
        var game = new GameState(mode, new FixedShapeSource(mode.Pieces, "P"));

        Assert.Equal(12, game.BoardColumns);
        var clone = game.Clone();

        Assert.Equal(mode.Id, clone.Mode.Id);
        Assert.Equal(game.BoardColumns, clone.BoardColumns);
        Assert.Equal(game.NextShapeId, clone.NextShapeId);

        clone.SetCell(0, 0, PieceType.I);
        Assert.Equal(0, game[0, 0]);
    }

    [Fact]
    public void BagShapeSource_OnlyProducesShapesFromCatalog()
    {
        var catalog = new PieceCatalog(new[]
        {
            PieceShape.Create(90, "A", 2, new[] { new Cell(0, 0), new Cell(1, 0), new Cell(0, 1) }),
            PieceShape.Create(91, "B", 2, new[] { new Cell(0, 0), new Cell(0, 1), new Cell(1, 1) })
        });

        var source = new BagShapeSource(catalog, new Random(12345));
        for (int i = 0; i < 40; i++)
        {
            var shape = source.Next();
            Assert.True(shape.Id is 90 or 91);
        }
    }

    [Fact]
    public void LegacyPieceProvider_FallsBackWhenCatalogLacksRequestedType()
    {
        var catalog = new PieceCatalog(new[]
        {
            PieceShape.Create(1, "I", 4, Piece.GetCells(PieceType.I, 0))
        });

        var source = new LegacyPieceShapeSource(new ScriptedProvider(PieceType.O), catalog);

        Assert.Equal(1, source.Next().Id); // 方块库没有 O → 退回库里唯一形状，而不是崩
    }

    // ---------------- 运行时切换模式 ----------------

    [Fact]
    public void SwitchableFactory_OnlySwitchesToKnownModesAndCycles()
    {
        var configuration = ElsfkConfigurationLoader.FromJson(PentominoJson);
        var factory = new SwitchableSessionFactory(configuration.Modes, new Random(7));

        Assert.Equal("classic", factory.Mode.Id);
        Assert.False(factory.TryUse("no-such-mode"));
        Assert.Equal("classic", factory.Mode.Id);

        Assert.True(factory.TryUse("pentomino"));
        Assert.Equal("pentomino", factory.Mode.Id);

        var game = factory.Create();
        Assert.Equal(8, game.Mode.Pieces.Shapes.Count);

        var next = factory.UseNext();
        Assert.NotNull(next);
        Assert.NotEqual("pentomino", next.Id);
    }

    // ---------------- 依赖注入容器 ----------------

    [Fact]
    public void Container_ResolvesNestedDependenciesAndCachesSingletons()
    {
        var container = new ServiceContainer()
            .RegisterInstance<IGameMode>(GameModes.Classic)
            .RegisterInstance(new Random(1))
            .Register<IGameSessionFactory, GameSessionFactory>();

        var factory = container.Resolve<IGameSessionFactory>();

        Assert.Same(factory, container.Resolve<IGameSessionFactory>());
        Assert.Equal("classic", factory.Mode.Id);
        Assert.NotNull(factory.Create());
    }

    [Fact]
    public void Container_MissingRegistration_ThrowsReadableError()
    {
        var container = new ServiceContainer().Register<IGameSessionFactory, GameSessionFactory>();

        var ex = Assert.Throws<ServiceResolutionException>(() => container.Resolve<IGameSessionFactory>());

        Assert.Contains("未注册", ex.Message);
        Assert.Contains("IGameMode", ex.Message);
    }

    [Fact]
    public void Container_CircularDependency_IsDetected()
    {
        var container = new ServiceContainer()
            .Register<CycleA, CycleA>()
            .Register<CycleB, CycleB>();

        var ex = Assert.Throws<ServiceResolutionException>(() => container.Resolve<CycleA>());

        Assert.Contains("循环依赖", ex.Message);
    }

    // ---------------- 随机输入鲁棒性 ----------------

    [Fact]
    public void RandomInput_OnConfiguredModes_NeverThrowsAndKeepsBoardConsistent()
    {
        // 用固定种子跑几百步随机操作：自定义方块、不同棋盘尺寸下不能越界、不能出现非法单元格。
        var configuration = ElsfkConfigurationLoader.FromJson(PentominoJson);
        var modes = new[] { configuration.Modes.Get("classic"), configuration.Modes.Get("pentomino") };
        var random = new Random(20261209);

        foreach (var mode in modes)
        {
            var game = new GameState(mode, new BagShapeSource(mode.Pieces, random));
            var allowedIds = new HashSet<int>(mode.Pieces.Shapes.Select(shape => shape.Id));

            for (int step = 0; step < 400 && !game.IsGameOver; step++)
            {
                switch (random.Next(6))
                {
                    case 0: game.MoveLeft(); break;
                    case 1: game.MoveRight(); break;
                    case 2: game.Rotate(); break;
                    case 3: game.Tick(); break;
                    case 4: game.SoftDrop(); break;
                    default: game.HardDrop(); break;
                }

                Assert.True(game.Score >= 0);
                Assert.True(game.Level >= 1);
                Assert.True(game.CurrentRotation is >= 0 and <= 3);

                for (int x = 0; x < game.BoardColumns; x++)
                {
                    for (int y = 0; y < game.BoardRows; y++)
                    {
                        int cell = game[x, y];
                        Assert.True(cell == 0 || allowedIds.Contains(cell));
                    }
                }
            }

            Assert.True(game.Lines >= 0);
            Assert.Equal(game.Level, mode.Levels.LevelFor(game.Lines));
        }
    }

    private sealed class CycleA
    {
        public CycleA(CycleB b) => B = b;
        public CycleB B { get; }
    }

    private sealed class CycleB
    {
        public CycleB(CycleA a) => A = a;
        public CycleA A { get; }
    }

    private sealed class ScriptedProvider : IPieceProvider
    {
        private readonly Queue<PieceType> _queue;

        public ScriptedProvider(params PieceType[] pieces) => _queue = new Queue<PieceType>(pieces);

        public PieceType Next() => _queue.Count > 0 ? _queue.Dequeue() : PieceType.O;
    }
}
