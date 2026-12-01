# 版本与发布

## 分支规则

- `main` 受保护：只能通过 PR 合并，禁止直接推送、强推和删除，对管理员同样生效。
- 合并前 CI 的 `verify` 必须通过，且分支要与 `main` 保持最新。
- 目前不要求审批，PR 作者可以自己合并；PR 上未解决的评论会阻止合并。

## 版本号规则

格式是 `v<主版本>.<次版本>.<修订号>[-<预发布标识>]`。

| 示例 | 含义 |
|---|---|
| `v0.1.0` | 正式版：Release 正常发布，`latest` 指向这个版本 |
| `v0.1.0-rc.1` | 预发布版：Release 标记为 Pre-release，`latest` 不动 |

- 版本号只以 git 标签为准。
- 不符合格式的标签发不出来：工作流的 `validate-version` 作业会直接失败，镜像和 Release 都不会产生。
- 标签打在 `main` 的提交上。发布后不移动、不复用同一个标签。

## 发版步骤

```bash
# 1. 改动已经通过 PR 合入 main，CI 通过
# 2. 在 main 的目标提交上打标签并推送
git fetch origin
git tag -a v0.1.0-rc.1 -m "v0.1.0-rc.1" origin/main
git push origin v0.1.0-rc.1
```

推送后工作流依次执行：校验版本号 → 构建、测试并验证容器 → 发布镜像 → 创建 GitHub Release。
任何一步失败都不会创建 Release。

推送后产生的镜像标签：

| 标签 | 正式版 | 预发布版 |
|---|---|---|
| `ghcr.io/philfanzhou/openagent.router:<版本号>` | 有 | 有 |
| `ghcr.io/philfanzhou/openagent.router:sha-<提交 SHA>` | 有 | 有 |
| `ghcr.io/philfanzhou/openagent.router:latest` | 更新 | 不更新 |

## 部署指定版本

```sh
export ROUTER_IMAGE=ghcr.io/philfanzhou/openagent.router:0.1.0-rc.1
docker compose --env-file deploy/.env -f deploy/compose.yaml pull router
docker compose --env-file deploy/.env -f deploy/compose.yaml up -d --no-build
```

回滚就是把 `ROUTER_IMAGE` 改回旧标签，再执行同样的 `pull` 和 `up -d --no-build`。
如果拉取时提示没有权限，到镜像包的 Package settings 里检查可见性。

## 与 OpenAgent 的关系

`src/OpenAgent.Contracts` 和 `Hosting/` 是从 Engine 拷入的。这些接口有变更时，
Router 要和 OpenAgent 一起发版，并在 Release 说明里写明配套的版本。
