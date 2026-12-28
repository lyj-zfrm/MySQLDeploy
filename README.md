# MySQLDeploy

Windows 上的 MySQL 8.0.43 一键部署小工具（WinForms，.NET Framework 4.8，x64）。界面提供部署 MySQL、检测环境和清理 MySQL 三项功能。

> 本仓库只包含自有的部署工具源码，**不包含**任何第三方安装包、可执行文件、构建产物或数据库管理软件的安装/激活组件。

## 功能

- **一键部署 MySQL**：优先调用已安装的 MySQL Installer，否则从 `packages` 目录安装官方 MSI；随后安装/启动 `MySQL80` 服务并配置 `root@localhost`。
- **检测环境**：检查 MySQL 安装目录、数据目录、服务、注册表和系统 `PATH`。
- **清理 MySQL**：停止并删除 `MySQL80` 服务，清理安装目录、数据目录、注册表和 `PATH` 中的 MySQL 条目。此操作不可撤销。

## 准备第三方安装包

为遵守第三方软件的许可，安装包不随仓库分发。请从官方渠道自行下载，并在仓库根目录的 `packages` 文件夹中准备以下文件（`packages` 下除 `.gitkeep` 外的文件均被 Git 忽略）：

| 文件 | 是否必需 | 获取渠道 |
| --- | --- | --- |
| `mysql-installer-community-8.0.43.0.msi` | 首次部署必需 | [MySQL 官方下载](https://dev.mysql.com/downloads/installer/)（选择 8.0.43 的 Windows MSI；如使用其他版本，需同步调整 `MainForm.cs` 中的 `MysqlVersion`） |
| `vc_redist.x64.exe` | 可选（仅当系统尚未安装 VC++ 2015–2022 x64 运行库时需要） | [Microsoft 官方下载](https://aka.ms/vs/17/release/vc_redist.x64.exe) |

构建时，`packages` 中的文件会被复制到输出目录的 `packages` 子目录，程序运行时会从这里读取。安装包不会嵌入程序，也不会提交到 Git。

## 构建

环境要求：

- Windows 10/11 x64
- [.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/download/dotnet-framework/net48)（或已安装 .NET Framework 4.8 目标包的 Visual Studio 2022）
- .NET SDK（使用命令行构建时）

```powershell
dotnet build .\MySQLDeploy.csproj -c Release -p:Platform=x64
```

输出位于 `bin\x64\Release\net48\MySQLDeploy.exe`。也可以使用 Visual Studio 打开 `MySQLDeploy.csproj`，选择 `Release | x64` 构建。程序清单要求管理员权限，运行时请以管理员身份启动。

## 使用

1. 将官方安装包放入 `packages` 并按上文构建。
2. 以管理员身份运行生成的 `MySQLDeploy.exe`。
3. 点击“① 一键部署 MySQL”，等待日志显示部署完成。
4. 随后可用“② 检测环境”确认安装状态；“③ 清理 MySQL”会删除现有 MySQL 服务、数据目录及相关注册表项。

## 安全提示

- 部署脚本会将 `root@localhost` 的密码设置为固定值 `123456`，并切换为旧版 `mysql_native_password` 认证插件。这仅适合隔离的本地开发或实验环境；部署完成后应立即修改为强密码，并评估改用更安全的认证插件。
- “清理 MySQL”会不可逆地删除服务、安装目录、数据目录、注册表项和 `PATH` 入口，请先备份需要保留的数据库。
- 程序会安装 MSI、调用 `msiexec.exe`/`sc.exe` 并修改注册表和系统 `PATH`，请只在可信的管理员环境中运行。

## 目录结构

```text
MySQLDeploy/
├─ MainForm.cs           # 界面、MySQL 部署/检测/清理逻辑
├─ MySQLDeploy.csproj    # .NET Framework 4.8 WinForms 项目
├─ app.manifest.xml      # 管理员权限及系统兼容性声明
├─ packages/.gitkeep     # 本地放置官方安装包的目录（内容被忽略）
├─ .gitignore
└─ README.md
```

## 许可

本仓库MIT开源许可证。第三方安装包的使用受其各自许可条款约束。
