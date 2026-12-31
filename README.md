# 深空厨房 · 后厨翻修 / Deep Space Kitchen

在这座空间站，视频安全是一个法律概念。

## 作者与当前项目状态

Miao-block 和 nalomu-character（鸣海伊月）共同开发的《深空当铺：可能是偷的》（Probably Stolen）厨房模组。项目包含食材处理、烹饪模拟、后厨操作、食客和市场系统。

当前公开的是 0.4.49 开发源码。运行资源尚不完整，人物、磁带及部分物品共 61 张贴图暂缺。仓库不含游戏文件、音乐音频、已编译的模组或可直接安装的发行包。磁带目录仅记录曲目信息，供本地匹配。

## 本地构建

使用 .NET SDK 8.0.301 或 global.json 允许的后续版本。准备本机游戏安装目录，其中应包含 Probably Stolen_Data/Managed 及工程引用的程序集。在仓库根目录用 PowerShell 执行以下命令。

```powershell
$gameRoot = Read-Host '请输入游戏安装目录的完整路径'
Set-Location '项目/烹饪MOD开发/游戏接入'
dotnet build ./CookingPrototype.csproj -c Kitchen -p:CookingWall=true -p:CookingDiner=true "-p:GameRoot=$gameRoot" -warnaserror
```

构建产物位于工程目录的 `bin/Kitchen/netstandard2.1/CookingPrototype.dll`。核心烹饪模型位于同级的 `锅模型/Core`，可直接构建其中的 Cooking.Core.csproj。模组清单和已公开的运行贴图位于仓库根目录的 `assets/cooking_wok_prototype`。
