# 《AI 使用声明》模板

> **重要：这是模板，不是可以直接提交的声明。**
> 请每位组员按自己实际使用情况修改；没有使用 AI 的部分就写“未使用”。
> 课程明确说明：使用 AI 不加分、不使用不扣分，但**声明必须真实**。
> 如果保留本模板中的描述，请确保你确实参与并理解了对应代码，否则答辩时无法解释。

## 1. 项目信息

| 项目 | 内容 |
| --- | --- |
| 项目名称 | 俄罗斯方块（C# / .NET 10） |
| 课程 | （填写课程名称） |
| 组号 | （填写） |
| 提交日期 | （填写） |

## 2. 小组成员与分工

> 贡献比不得每人一致，请按实际情况填写。

| 学号 | 姓名 | 分工 | 贡献比 |
| --- | --- | --- | --- |
| （填写） | （填写） | （例如：核心玩法、渲染） | （例如：30%） |
| （填写） | （填写） | （例如：SQLite 数据层、异常处理、测试） | （例如：40%） |
| （填写） | （填写） | （例如：报告、演示视频、测试） | （例如：30%） |

## 3. 是否使用 AI

- [ ] 使用了 AI 工具（请继续填写第 4、5 节）
- [ ] 未使用 AI（请写“未使用”，并说明主要参考资料与调试方法，可删除第 4、5 节）

## 4. 使用的 AI 工具与用途

| 工具 | 版本/入口 | 使用位置 | 具体用途 |
| --- | --- | --- | --- |
| DeepSeek 编程助手（DeepSeek Harness，模型 `deepseek-flash`） | （填写日期/入口） | 功能 5：SQLite 数据层 | 生成 `Elsfk.Data` 初版、仓储接口与降级装饰器、异常分类、xUnit 测试和 README/报告素材初稿 |
| （如有其他工具，请补充） | | | |

### 4.1 AI 参与的文件（请按实际勾选）

- [ ] `src/Elsfk.Data/SqliteScoreRepository.cs`
- [ ] `src/Elsfk.Data/ScoreDatabaseSchema.cs`
- [ ] `src/Elsfk.Data/SqliteScoreRepositoryOptions.cs`
- [ ] `src/Elsfk.Core/Scores/*`（模型、接口、内存仓储、降级装饰器、ScoreService）
- [ ] `src/Elsfk.Core/HighScoreStore.cs`（XML 原子写与损坏隔离改造）
- [ ] `src/Elsfk.Core/Storage/StoragePathResolver.cs`
- [ ] `src/Elsfk.ConsoleApp/Program.cs`、`ConsoleRenderer.cs`（排行榜界面接入）
- [ ] `tests/Elsfk.Core.Tests/*`、`tests/Elsfk.Data.Tests/*`
- [ ] `README.md`、`docs/*`

## 5. AI 输出的错误、偏离与人工修改

> 这一节是评分重点：请写出你**实际发现并修改**的问题，而不是泛泛说“已人工检查”。
> 可参考下面这些真实出现过的点，但只保留你亲自处理过的。

- [ ] AI 初版把 `HighScoreStore` 的属性命名为 `Path`，与 `System.IO.Path` 冲突，
      导致 `Path.GetFullPath` 编译失败；人工改名为 `FilePath`。
- [ ] AI 初版用 `StringWriter` 接 XML 序列化，声明编码为 UTF-16 但实际按 UTF-8 写盘；
      人工改为先写 `MemoryStream` 再写字节。
- [ ] AI 初版没有统计 WAL 文件，性能测试把 200 条记录误报成 4 KB；人工改为统计
      `db + -wal + -shm`。
- [ ] AI 初版的数据库 busy 测试使用默认 3 秒超时，测试很慢；人工注入 100 ms 超时和
      0 次重试，让失败路径变快且稳定。
- [ ] AI 初版没有处理数据库结构版本过高；人工补充 `PRAGMA user_version` 检查和
      `FutureSchemaVersion_IsRejected` 测试。
- [ ] （继续补充你实际发现的问题）

## 6. 人工验证记录

> 请填写你实际执行过的命令和结果，不要编造。

| 验证项 | 命令/操作 | 结果 |
| --- | --- | --- |
| 构建 | `dotnet build Elsfk.sln -c Release` | （填写） |
| 单元测试 | `dotnet test Elsfk.sln -c Release` | （填写通过数/失败数） |
| 正常运行 | `dotnet run --project src/Elsfk.ConsoleApp -c Release` | （填写） |
| 损坏数据库 | 用文本覆盖 `elsfk.db` 后启动 | （填写是否自动备份/重建） |
| 删除 XML | 删除 `highscore.xml` 后启动 | （填写最高分是否从数据库恢复） |
| 只读目录 | 将程序放到只读目录或设置 `ELSFK_DATA_DIR` 为不可写路径 | （填写是否降级且不崩溃） |

## 7. 声明

我们确认：

1. 以上声明真实、完整，没有隐瞒 AI 的使用；
2. 对 AI 生成的代码，我们已逐行阅读、运行、修改，并能够在验收时解释其设计；
3. 没有直接提交未经消化的网络或 AI 成品；
4. 如声明与验收表现不符，愿意按学校规定接受处理。

| 学号 | 姓名 | 签名 | 日期 |
| --- | --- | --- | --- |
| | | | |
| | | | |
| | | | |
