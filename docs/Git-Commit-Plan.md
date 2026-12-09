# Git 提交建议（不是伪造记录）

> 课程要求：提交记录不少于 12 次、分布在至少 4 个不同日期，且不能一次性提交整个工程。
> 这份文档只是**提交顺序建议**，请按你们真实的开发日期提交，不要修改系统时间或伪造历史。
> 如果基础版已经有仓库，就在原仓库上按功能分多次提交；如果是新仓库，从导入基础版开始。

## 建议的提交拆分

| 序号 | 建议提交信息 | 主要内容 |
| --- | --- | --- |
| 1 | `chore: 导入基础版俄罗斯方块工程` | 原始 Core / ConsoleApp / 测试 |
| 2 | `test: 补充碰撞、旋转、消行、计分测试` | GameStateTests |
| 3 | `fix: 加固 XML 最高分读写` | 原子写、损坏隔离、文件占用 |
| 4 | `refactor: 抽出成绩模型与仓储接口` | GameRecord、IScoreRepository |
| 5 | `feat: 增加内存成绩仓储与降级装饰器` | InMemory、Resilient、ScoreStorageStatus |
| 6 | `feat: 增加 SQLite schema 与仓储` | Elsfk.Data、表/索引 |
| 7 | `feat: 处理数据库损坏、锁定、只读与版本升级` | quick_check、busy、user_version |
| 8 | `feat: 接入成绩服务与 XML/数据库双写` | ScoreService、ScoreSubmission |
| 9 | `feat: 开始界面与结算排行榜` | ConsoleRenderer、Program |
| 10 | `feat: 数据目录自动回退` | StoragePathResolver |
| 11 | `test: 增加 SQLite 持久化、异常、并发、性能测试` | Elsfk.Data.Tests |
| 12 | `test: 增加成绩服务与 XML 异常测试` | ScoreServiceTests、HighScoreStoreTests |
| 13 | `docs: 增加 README、功能五说明与演示脚本` | README、docs |
| 14 | `build: 增加 Release 发布配置与运行说明` | publish、global.json、NuGetAudit |
| 15 | `fix: 处理中文宽度与窗口过小` | FitDisplay、SafeSetCursor |
| 16 | `chore: 清理运行期数据并补充 .gitignore` | .gitignore |

## 注意事项

1. **不要把 `bin/`、`obj/`、`publish/`、`elsfk.db`、`highscore.xml` 提交进仓库**，
   `.gitignore` 已经覆盖；发布产物单独打包提交。
2. 每次提交尽量只做一件事；提交信息用“动词 + 对象”，方便老师看出进度。
3. 如果某个 bug 是调试后修复的，保留“发现问题 → 修复 → 加测试”的两次提交，
   比一次性大提交更能反映真实过程。
4. 报告中引用提交记录时，可以用 `git log --date=iso --pretty=format:"%h %ad %s"` 截图。
5. 如果使用 AI 辅助，AI 生成的初版和人工修改最好分开提交，便于说明“哪些被修改过”。

## 快速检查

```powershell
git log --oneline --decorate
git log --date=short --pretty=format:"%ad %s" | Group-Object { $_.Substring(0,10) }
git status --short
```
