# 协作开发规范（轻量分支流）

本文档约定 `XXT.Aging` 仓库的日常协作方式，目标：**两个人同时开发也不互相覆盖、不冲突**。

## 核心原则

1. `master` 永远保持可编译、可运行，是唯一稳定线。
2. **不直接在 `master` 上提交、推送**；所有改动都在短生命周期的功能分支上完成，通过 Pull Request（PR）合并进 `master`。
3. 每完成一个需求/修复就尽快合并，分支存活时间尽量不超过 1～2 天；合并后删除该分支。

## 分支命名

| 前缀 | 用途 | 示例 |
|---|---|---|
| `feature/` | 新功能 | `feature/can-readback` |
| `fix/` | 缺陷修复 | `fix/aging-timer` |
| `docs/` | 文档 | `docs/git-workflow` |
| `refactor/` | 重构（不改功能） | `refactor/device-manager` |

分支名用英文小写 + 连字符；提交信息（commit message）用简短中文说明「改了什么」。

## 日常流程

### 1. 开始一项新工作

```bash
git checkout master
git pull --ff-only              # 只做快进更新，避免在 master 上产生合并提交
git checkout -b feature/xxx     # 从最新 master 切出功能分支
```

### 2. 开发并提交

```bash
git status                      # 确认改动的文件，不要把 bin/obj/本地数据库/日志提交进去
git add <要提交的文件>           # 建议指定文件，少用 git add -A
git commit -m "改动说明"
```

### 3. 推送并提 PR

```bash
git push                        # 首次推送会自动建立同名远程分支（已配 push.autoSetupRemote）
```

然后到 GitHub 仓库页面点「Compare & pull request」：
- **base** 选 `master`，**compare** 选你的功能分支；
- 标题写清楚做了什么，描述里写「改了什么 / 怎么验证 / 影响范围」；
- 请另一位同事 Review 后合并（Squash merge 或 Merge commit 均可）。

### 4. 合并后清理

```bash
git checkout master
git pull --ff-only
git branch -d feature/xxx       # 删除本地已合并分支；远程分支在 PR 合并时勾选删除
```

## 保持分支同步 / 解决冲突

如果开发期间 `master` 有了新提交（队友的改动），先把 `master` 合并进自己的分支再继续：

```bash
git fetch origin
git rebase origin/master        # 历史更线性；不习惯 rebase 可用 git merge origin/master
# 若有冲突：解决后执行 git add <文件> 然后继续
#   rebase 方式：git rebase --continue
#   merge 方式：git add <文件> && git commit
git push --force-with-lease     # 仅允许对自己的功能分支使用，绝不对 master 强推
```

## 禁止事项

- 禁止直接向 `master` 推送；禁止对 `master` 强推（`--force`）。
- 禁止提交编译产物与本地文件：`bin/`、`obj/`、`.vs/`、`*.user`、本地 `*.db`、日志、`*.log`、`*.binlog`（`.gitignore` 已覆盖大部分，提交前以 `git status` 为准）。
- 禁止提交大体积二进制文件（如 > 5 MB 的 DLL/安装包）；确有需要先和对方沟通。
- 不要把本机绝对路径、个人配置写进代码或文档。

## 提交前自检

```bash
dotnet build XXT.Aging.sln      # 目标框架 net472，C# 7.3，确保 0 错误再推送
```

本地也可在 Visual Studio 中打开 `XXT.Aging.sln` 直接编译；程序自测参数：`XXT.Aging.exe --selftest`、`XXT.Aging.exe --snapshot`。

## 仓库管理员一次性设置：保护 master（强烈建议）

只有仓库所有者（`Parker-w3`）能设置。在 GitHub 仓库页面：

**Settings → Branches → Add branch protection rule**
- Branch name pattern：`master`
- 勾选 **Require a pull request before merging**（可再勾 Require approvals: 1）
- 勾选 **Require branches to be up to date before merging**
- 勾选 **Block force pushes**
- （可选）**Do not allow bypassing the above settings**，保存

设置后任何人（包括管理员）都不能直接向 `master` 推送，只能通过 PR 合并，从而在机制上避免两人同时直推 `master` 造成冲突或覆盖。

## 本地已做好的配置（供参考）

克隆仓库后，在本仓库目录内已执行：

```bash
git config pull.ff only             # master 上拉取只允许快进
git config push.autoSetupRemote true # 首次推送自动建立远程分支跟踪
```

新同事克隆后建议也执行这两条命令及 git 身份配置（`git config user.name` / `user.email`）。
