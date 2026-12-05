# ShiroStatus

在群聊或私聊发送 `#shiro` 或 `#Shiro状态`（也接受 `#Shiro`、`#shiro状态`），回复示例（数据以宿主快照为准）：

```text
==== ShiroBot 状态 ====
版本: 1.0.4 (abcdef)
环境: macOS 27.0.1 arm64 && .NET 11.0.0
运行时长: 0天 0小时 9分钟
内存占用: 128.5 MB
接收消息: 256 条
适配器: OneBot v1.2.3
```

发送 `#moshiro` 回复一张机器状态卡片

## 本地开发

```sh
cd Shirobot.Plugin.ShiroStatus
dotnet build -c Debug          # 构建并复制 DLL/PDB 到开发宿主
sh scripts/dev.sh --prepare    # 准备环境，不启动
sh scripts/dev.sh              # 构建并启动
```

