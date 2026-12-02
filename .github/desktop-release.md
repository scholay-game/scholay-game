# 发布 Windows 和 macOS 社区版

默认分支为 `main`。每个版本包含 Windows x64 和 macOS Universal 两个 ZIP。两个包都带有 `LICENSES/LICENSE`（MIT 软件许可）与 `LICENSES/LICENSE-IP.md`（社区创作许可）。

## 首次接入

在仓库启用 GitHub Actions，并为 CI 准备能在临时 Linux runner 上取得 Unity 席位的授权。Personal 账号在 **Settings → Secrets and variables → Actions** 配置 `UNITY_EMAIL` 与 `UNITY_PASSWORD`。使用序列号的账号可再配 `UNITY_SERIAL`，适用于该构建环境的许可证文件可用 `UNITY_LICENSE`。首次试包须确认 Unity 能无人值守地激活、编译和归还席位。需要交互验证时，应先解决 CI 账号的授权问题。

发布维护者管理 `v*` 标签的创建、更新与删除。发布工作流消费 `main` 头部的受信任提交。外部 PR 走独立的源码检查，发布工作流没有 PR 触发器。

## 试包

在 **Actions → Desktop release → Run workflow** 选择 `main`，填写三段数字版本（例如 `1.2.3`）。两个 GitHub 托管 Ubuntu 作业使用项目指定的 Unity 版本，分别生成 Windows Mono 与 macOS Mono Player。macOS runner 校验版本、双架构和代码签名，再压缩应用。Windows 和 Mac 各自解开最终 ZIP，实际启动游戏，验证从大厅进入主场景并生成存活的角色。

两端通过后，从该次运行的 `windows-player`、`macos-player` artifacts 分别下载 ZIP。保留期为 14 天。用于在 runner 间保留执行权限的 `mac-app` 是临时产物，保留一天。

## 正式发布

确认准备发布的源码已在 `main` 头部，创建并推送新版本标签。

```bash
git fetch origin main --tags
git tag -a v1.2.3 origin/main -m 'Scholay Game 1.2.3'
git push origin refs/tags/v1.2.3
```

工作流从标签提交重新构建两个平台。两端通过原生启动检查后，发布作业再次验证标签和 `main`，将两个 ZIP 和 `SHA256SUMS` 上传至同一个草稿，核对附件再公开。重试可续传该次 Actions 运行已创建的草稿。已有正式版本不会被覆盖。构建期间主线前进时，应使用新版本标签从新提交发布。

下载者可在 macOS 上运行 `shasum -a 256 -c SHA256SUMS`，在 Windows 上用 `Get-FileHash .\ScholayGame-1.2.3-windows-x64.zip -Algorithm SHA256` 对照校验文件。Mac 包使用 ad hoc 签名；Developer ID、公证和 Windows Authenticode 尚未配置。升级 Unity 时同步更新项目编辑器版本和工作流中的镜像摘要。

## 本地复现

在 Mac 安装项目指定的 Unity、Windows Build Support (Mono) 及 Xcode Command Line Tools，登录有席位的本地 Editor。使用干净的游戏源码与已提交的许可文件执行以下命令。

```bash
bash scripts/build-desktop-release.sh 0.0.0
python3 scripts/smoke-desktop-release.py "builds/desktop-release/0.0.0-$(git rev-parse HEAD | cut -c1-12)/ScholayGame-0.0.0-macos-universal.zip"
```

Windows 使用 `python scripts/smoke-desktop-release.py <Windows ZIP 路径>` 检查对应包。脚本为每次启动创建临时存档。两端 ZIP 均可在 `builds/desktop-release/<版本>-<12位提交号>/` 找到。

## 验收已有草稿包

需要测试本地打好的版本时，维护者在本仓准备一个未发布草稿，标签按 `preview-<版本>-<源码 SHA 前 12 位>` 命名，`target_commitish` 填写 `main` 历史中的完整 40 位构建提交。上传对应版本的 Windows x64 ZIP、macOS Universal ZIP 和 `SHA256SUMS`。在 **Actions → Verify desktop draft → Run workflow** 选择 `main`，填写 `version` 和 `source_commit`。准备作业通过同仓 API 读取草稿并校验三个附件；GitHub 要求读取草稿的身份具有推送权限。两个只读托管作业使用该源码提交的启动脚本，分别在 Windows 与 Mac 解包进入游戏。工作流中的成品 artifact 保留一天，公开仓库的登录读者可以下载。流程无需 Unity 凭据，草稿由维护者单独发布。
