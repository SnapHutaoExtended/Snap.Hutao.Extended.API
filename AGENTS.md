# Snap.Hutao.Extended.API – Agent Handbook

本仓库是胡桃延续版的独立公共 API 服务，从上游 `Snap.Hutao.Server` 完全拆分而来。项目采用单项目结构，不引用服务端仓库的任何项目或程序集。

## 目录结构

```
src/Snap.Hutao.Extended.API/
├── Snap.Hutao.Extended.API.sln
├── docker-compose.yml
├── run.sh
├── .env                 # 本地配置，已忽略
├── .env.example         # 配置模板
└── Snap.Hutao.Extended.API/
    ├── Controller/     对外 HTTP 接口
    ├── Core/           通用异步原语、辅助类型与 .env 加载
    ├── Extension/      扩展方法
    ├── Model/          AppDbContext、实体、DTO 与响应模型
    ├── Option/         AppOptions 及配置扩展
    ├── Service/        Yae 元数据等业务服务
    ├── wwwroot/        静态页面
    ├── Program.cs      应用入口
    └── Snap.Hutao.Extended.API.csproj
```

## 构建与运行

```bash
dotnet build src/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API.sln
dotnet run --project src/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API.csproj
```

## 数据库配置

- API 会访问主业务库（与 `Snap.Hutao.Extended.Server` 相同的数据库结构）。
- 连接串由本仓库根解决方案目录的 `.env` / 环境变量单独维护，不读取服务端的配置文件。
- 使用 `ConnectionStrings__ApiMysql8` 配置；模板见 `src/Snap.Hutao.Extended.API/.env.example`。
- 数据库迁移由 [Snap.Hutao.Extended.Server](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server) 维护。

## 配置加载

- `.env` 由 `Core/DotEnvConfiguration` 在启动时加载，会从当前目录和程序目录逐级向上查找。
- 键名使用 ASP.NET Core 环境变量格式，嵌套配置使用双下划线，例如 `App__StaticRawBaseUrl`。
- 真实环境变量优先于 `.env`；`.env` 已被忽略，禁止提交。修改配置项时同步更新 `.env.example`。

## 编码规范

- 启用 StyleCop，`.editorconfig` 位于 `src/Snap.Hutao.Extended.API`，`stylecop.json` 位于项目目录。
- 不得移除或修改现有版权头部注释。
- 公开的控制器动作应使用 `[SwaggerOperation]` 提供 `Summary` 与 `Description`。
- `using` 指令放在 namespace 之外，优先使用 file-scoped namespace。

## 跨仓协作

任务分派、文件写入边界和交接遵循[开发与 Agent 协作规范](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Docs/blob/main/docs/zh/development/engineering/collaboration.md)。本仓库及相邻服务的行为、演练和回滚见[云服务与公共 API 维护](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Docs/blob/main/docs/zh/development/engineering/services.md)。多仓工作区可直接读取同级 Docs 仓库的 `docs/zh/development/engineering/`。修改 API 消费契约、共享库结构或公共资源时，向相关实现者交接受影响版本、兼容方案和验证结果。
