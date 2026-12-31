# 参与深空厨房开发

## 从哪里开始

| 要改的内容 | 入口 |
| --- | --- |
| 烹饪模型与评分 | [Cooking.Core](src/Cooking.Core/) |
| 游戏接入、交互、界面和交易 | [Cooking.Game](src/Cooking.Game/) |
| 食客行为 | [Cooking.Dining](src/Cooking.Dining/LineWorker.cs) |
| 食材保鲜 | [Cooking.Preservation](src/Cooking.Preservation/Freshness.cs) |
| 模组清单与贴图 | [assets/cooking_wok_prototype](assets/cooking_wok_prototype/) |

[游戏工程](src/Cooking.Game/CookingPrototype.csproj)直接编译核心模型、食客和保鲜源码。核心模型也能独立构建。新增源码时，核对游戏工程的 `Compile` 引用，尤其是食客和保鲜目录下的新文件。

## 提交改动

1. 从最新的 `main` 创建分支。没有写入权限时，先 Fork 仓库。功能、修复和重构分别用 `feature/`、`fix/`、`refactor/` 前缀。
2. 新增目录和文件使用英文，路径尽量简短，避免空格。游戏文案和说明文档可以使用中文。移动资源时一并更新引用。
3. 把目录调整和玩法变更分开提交。提交前检查 `git diff --cached`，不要上传游戏文件、个人存档、令牌、本机绝对路径或未经授权的素材。
4. 按 [README 的构建步骤](README.md#本地构建)检查改动。涉及游戏接入时构建完整模组。涉及交互时，写明从哪一步进入、做了什么、看到了什么。
5. 向 `main` 提交 Pull Request，简要说明改动和验证结果。未实机验证的部分请注明。
