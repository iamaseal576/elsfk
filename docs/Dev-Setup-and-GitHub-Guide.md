# 上手手册：装环境 → 打开工程 → 跑起来 → 传到 GitHub

> 适用：Windows 10/11，本工程 = `Elsfk.sln`（.NET 10，控制台版）。
> 全程用 PowerShell 最稳；VS 2022 和 VS Code 两种方式都写了，**任选一种**，命令行的部分两边通用。

---

## 一、先装 .NET 10 SDK（必须）

工程里的 `global.json` 写死了：

```json
{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" } }
```

意思是“必须用 10.x 的 SDK”。只装了 .NET 9 会报 `NETSDK1045` / “找不到 10.0.100”。

### 1. 检查现在装了什么

```powershell
dotnet --list-sdks
```

看到 `10.0.xxx` 就跳过本节；只看到 `9.0.xxx` 就继续。

### 2. 安装（两种任选）

**方式 A：winget（推荐）**

```powershell
winget install Microsoft.DotNet.SDK.10
```

**方式 B：官网安装包**

打开 <https://dotnet.microsoft.com/download/dotnet/10.0> → 下载 **SDK 10.0.x (x64)** →
双击安装 → 重开 PowerShell。

### 3. 验证

```powershell
dotnet --list-sdks
dotnet --version        # 该输出 10.0.x
```

> 备注：本工程本身零第三方依赖（只有 `Elsfk.Data` 用了 `Microsoft.Data.Sqlite`、
> 测试用了 xUnit），第一次 `dotnet restore` 需要联网下载这几个包，之后可离线。

---

## 二、打开工程

### 方式 A：Visual Studio 2022（图形界面）

1. 打开 **Visual Studio 2022**（本机已装 Community 17.14）。
2. 菜单 **文件 → 打开 → 项目/解决方案**，选 `elsfk\Elsfk.sln`。
   如果没有看到 `.sln`，也可以直接打开 `elsfk\src\Elsfk.ConsoleApp\Elsfk.ConsoleApp.csproj`。
3. 右侧“解决方案资源管理器”里该出现 5 个项目：
   `Elsfk.Core`、`Elsfk.Data`、`Elsfk.ConsoleApp`、`Elsfk.Core.Tests`、`Elsfk.Data.Tests`。
4. 右键 `Elsfk.ConsoleApp` → **设为启动项目**。
5. 菜单 **生成 → 生成解决方案**（Ctrl+Shift+B），输出窗口该显示“0 个错误”。
6. 按 **F5** 运行，或 **Ctrl+F5**（不调试运行，控制台更流畅）。
7. 想带参数运行：**项目 → 属性 → 调试 → 常规 → 命令行参数**，填：

   ```text
   --mode pentomino --player 张三
   ```

   保存后再 F5。

**VS 里跑单元测试**：菜单 **测试 → 测试资源管理器**（Ctrl+E, T）→ 点“全部运行”，
该该看到 75 个测试（Core 63 + Data 12）全部通过。

### 方式 B：VS Code（轻量，推荐给只在命令行跑的人）

1. 打开 **VS Code** → 左侧扩展（Ctrl+Shift+X）→ 搜索并安装 **C# Dev Kit**（会连带安装 C# 扩展）。
2. **文件 → 打开文件夹** → 选 `elsfk` 这个文件夹（注意是文件夹，不是 .sln）。
3. 打开终端（Ctrl+`），执行：

   ```powershell
   dotnet restore Elsfk.sln
   dotnet build Elsfk.sln -c Release
   dotnet run --project src/Elsfk.ConsoleApp -c Release
   ```

4. 想在 VS Code 里按 F5 调试：第一次按 F5 会提示生成 `launch.json`，选 **.NET 5+ / .NET Core**，
   把 `program` 改成 `src/Elsfk.ConsoleApp/bin/Release/net10.0/Elsfk.ConsoleApp.dll`，
   `args` 里加 `"--mode", "classic"` 即可。
5. 跑测试：左侧“测试”图标（烧瓶）→ 运行全部；或者直接：

   ```powershell
   dotnet test Elsfk.sln -c Release
   ```

### 方式 C：纯命令行（最不容易出问题）

```powershell
cd <解压目录>\elsfk
dotnet build Elsfk.sln -c Release
dotnet run  --project src/Elsfk.ConsoleApp -c Release -- --player 张三
dotnet test Elsfk.sln -c Release
```

---

## 三、玩之前先认识 4 条命令

| 命令 | 作用 |
| --- | --- |
| `dotnet run --project src/Elsfk.ConsoleApp -c Release` | 运行游戏（默认 classic 模式） |
| `... -- --mode wide` | 用宽屏 16×18 模式 |
| `... -- --mode pentomino` | 用示例的五格方块模式 |
| `... -- --list-modes` | 只列出全部模式、配置来源和配置警告，然后退出 |
| `... -- --config D:\myconfig` | 用指定的配置目录（默认用程序目录下的 `config`） |

游戏内按键：`← →` 移动、`↑` 旋转、`↓` 软降、`空格` 硬降、`P` 暂停、`L` 排行榜、`M` 切换模式（开始界面）、`R` 重开、`Esc` 退出。

---

## 四、传到 GitHub（仓库已经有了：`iamaseal576/elsfk`）

> 现状：GitHub 上已经有这个仓库和 12 次提交，但**你本机 `E:\c#俄罗斯方块大作业\elsfk` 没有 `.git`**
> （大概是网页上传的）。所以第一步是把仓库克隆下来，再把新代码覆盖进去，千万别 `git init` 后强推，会冲掉同学的记录。

### 1. 配置身份（只需一次）

```powershell
git config --global user.name  "你的名字"
git config --global user.email "你的GitHub邮箱"
git config --global core.autocrlf true      # Windows 换行，避免整文件 diff
git config --global credential.helper manager
```

### 2. 克隆仓库到一个新目录

```powershell
cd D:\
git clone https://github.com/iamaseal576/elsfk.git elsfk-git
cd D:\elsfk-git
git log --oneline -5          # 该该能看到同学那 12 次提交
```

### 3. 把本次的代码覆盖进去

把压缩包解压后的 `elsfk\` 里的内容**覆盖**到 `D:\elsfk-git\`（保留 `.git` 文件夹！）。
覆盖后检查：

```powershell
git status --short
```

该该只出现你负责的文件（`src/Elsfk.Core/Extensibility/**`、`src/Elsfk.ConsoleApp/Composition/**`、
`config/**`、`tests/.../ExtensibilityTests.cs`，以及 4 个被改的既有文件）。
如果出现 `bin/`、`obj/`、`*.db`，说明 `.gitignore` 没生效或者文件已被跟踪：

```powershell
# 仅仅取消跟踪，不删本地文件
git rm -r --cached bin obj publish 2>$null
```

### 4. 第一次先确认能编译

```powershell
dotnet build Elsfk.sln -c Release
dotnet test  Elsfk.sln -c Release
```

编译不过就别提交，先看第五节。

### 5. 按 4 个发展时期提交（见 `docs/Feature4-Commit-Plan.md`）

每次提交的模板：

```powershell
git status --short                       # 确认只有本次的文件
git add <本次涉及的文件...>              # 具体文件清单在提交计划里
git diff --cached --stat                 # 再确认一次
git commit -m "feat(core): 新增方块形状模型与旋转几何"
```

第一次 `git push` 会弹窗让你登录 GitHub（浏览器授权即可）：

```powershell
git push origin main
```

### 6. 推送后检查

```powershell
git log --oneline -16
git log --date=short --pretty=format:"%ad" | Group-Object | Select-Object Count,Name
```

- 能看到 ≥12 次你的提交；
- 日期分组 ≥4 组（对该 4 个发展时期）；
- GitHub 网页刷新后，提交时间与本地一致。

### 7. 如果 push 被拒绝

```powershell
git pull --rebase origin main
git push origin main
```

`rejected (fetch first)` = 远端有你本地没有的提交（同学又推了），先 rebase 再推。
如果冲突：

```powershell
git status                 # 看冲突文件
# 手动改掉 <<<<<<< ======= >>>>>>>
git add <冲突文件>
git rebase --continue
```

### 8. 可选：用分支（老师要求每人独立分支时）

```powershell
git checkout -b feature/extensible-architecture
# ... 按计划提交 ...
git push -u origin feature/extensible-architecture
```

然后在 GitHub 网页点 **Compare & pull request** 合并到 `main`，PR 本身就是很好的过程材料。

---

## 五、常见错误速查

| 现象 | 原因 | 解决 |
| --- | --- | --- |
| `NETSDK1045` / “找不到 10.0.100” | 没装 .NET 10 SDK | 第一节，装完重开终端 |
| `NU1101 / 无法加载源` | 没网 / 代理 | 连网后 `dotnet restore`；或换手机热点 |
| `不能打开项目 … 因为找不到 SDK`（VS） | VS 版本太旧或未识别 SDK | 用 VS Code / 命令行；或更新 VS 2022 到 17.14+ |
| 中文显示成方块 | 终端字体不含中文 | Windows Terminal → 设置 → 外观 → 字体选“等宽/MS Gothic” |
| 画面滚动、边框错位 | 终端窗口太小 | 拉到 70 列 × 20 行以上；游戏会提示 |
| `dotnet run` 后闪退 | 在“输出”被重定向的环境运行 | 用真实的 Windows Terminal / cmd 窗口运行 |
| `git push` 提示 `Permission denied (publickey)` | 没配置凭据 | `git config --global credential.helper manager`，重推，浏览器登录 |
| 提交里混进 `bin/` | 先 add 了再想 ignore | `git rm -r --cached bin obj`，再提交 |

---

## 六、给老师演示时的 3 条命令（背下来）

```powershell
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --list-modes
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode wide
dotnet run --project src/Elsfk.ConsoleApp -c Release -- --mode pentomino
```

演示“只改 JSON 就新增东西”时，打开 `src/Elsfk.ConsoleApp/config/extensions/10-sample-pentomino.json`，
现场加一个形状（照抄 `P` 那段、改 `id`/`name`/`cells`），保存 → 重新运行 `--list-modes`。
**不需要重新编译**，这是最能说明“可扩展架构”的动作。
