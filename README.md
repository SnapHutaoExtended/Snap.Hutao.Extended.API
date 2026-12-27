# Snap.Hutao.Extended.API

胡桃非官方延续版（Snap Hutao Unofficial Extended，简称 HutaoUE）的独立公共 API 服务，负责客户端补丁信息、静态资源跳转、官方启动器壁纸、Enka 代理、客户端特征文件等对外接口。

[源码与仓库](https://docs.hutao.dakang233.com/zh/development/repositories) · [客户端源码](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended) · [胡桃云与通行证源码](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server) · [部署说明](deployment/README.md)

公共 API 从上游 `Snap.Hutao.Server` 拆分而来，可独立构建和部署。胡桃云服务端负责通行证和主数据库迁移。两个服务访问同一主数据库，各自通过 `.env` 配置连接。

本项目基于 SnapHutaoRemasteringProject/Snap.Hutao.API 的 `1a64b95c7dfcaf9803fd1eeefc6505064e789786` 延续维护，保留 API 路由和源文件[许可证](LICENSE)。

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
    ├── Properties/     启动配置
    ├── wwwroot/        静态页面
    ├── Program.cs      应用入口
    └── Snap.Hutao.Extended.API.csproj
```

## 配置（.env）

复制 `src/Snap.Hutao.Extended.API/.env.example` 为同目录的 `.env`，填入真实配置。应用启动时会自动查找并加载 `.env`（从当前目录和程序目录逐级向上），无需修改代码。

| 配置项 | 说明 |
|---|---|
| `ConnectionStrings__ApiMysql8` | API 自己的 MySQL 连接串。API 会访问主业务库（与 `Snap.Hutao.Extended.Server` 相同的数据库结构），但连接串由本服务单独维护。 |
| `App__JwtRaw` | JWT 签名密钥，必须与签发方保持一致。 |
| `App__StaticRawBaseUrl` | 图片静态资源根地址。 |
| `App__StaticZipBaseUrl` | 压缩包静态资源根地址。 |
| `App__StaticClientBaseUrl` | 客户端特征文件根地址。 |
| `App__YaeMetadataPath` | 可选。指向只读 Yae 二进制元数据快照的绝对路径，须位于 `wwwroot` 外，最大 8 MiB。 |
| `App:YaeRegions` | 动态生成所用的版本映射。以完整游戏版本为键，值为已核实的国服 `Chinese` 和国际服 `Oversea` 两个构建标识。当前内置 `7.3.0`。 |
| `App__StaticMetadataBaseUrl` | 元数据包根地址。 |
| `App__StaticLowRawBaseUrl` | 可选，高质量压缩图片目录，默认为 `StaticRawBaseUrl` 的同级 `low`。 |
| `App__StaticLowZipBaseUrl` | 可选，高质量压缩包目录，默认为 `StaticZipBaseUrl` 的同级 `low_zip`。 |
| `App__StaticSizeUrl` | 可选，静态资源大小清单，默认为 `StaticZipBaseUrl` 父目录下的 `size.json`。 |

真实环境变量的优先级高于 `.env`，因此 Docker/Kubernetes 注入的环境变量会覆盖文件中的值。`.env` 已被 `.gitignore` 忽略，请勿提交。

## 构建与运行

```bash
dotnet build src/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API.sln
dotnet run --project src/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API.csproj
```

默认监听 `http://localhost:5077`。启动前请确保 `src/Snap.Hutao.Extended.API/.env` 已配置完成，并且可以连接到主业务库。

使用 `dotnet test tests/Snap.Hutao.Extended.API.Tests -c Release` 离线验证客户端特征文件接口。测试使用模拟 HTTP 响应和合成元数据，无需运行数据库、游戏或外部采集器。

## Docker

```bash
cd src/Snap.Hutao.Extended.API
docker compose up -d
```

或手动构建：

```bash
cd src/Snap.Hutao.Extended.API
docker build -f Snap.Hutao.Extended.API/Dockerfile -t snap-hutao-api .
docker run -d -p 127.0.0.1:5077:8080 --env-file .env snap-hutao-api
```

## 主要接口

| 路由 | 说明 |
|---|---|
| `GET /patch/hutao` | 最新客户端安装包信息 |
| `GET /git-repository/all` | 仓库列表 |
| `GET /static/raw/{category}/{fileName}` | 图片资源 302 |
| `GET /static/zip/{fileName}` | 压缩包资源 302 |
| `GET /static/metadata/**` | 元数据包 302 |
| `GET /static/size` | 静态资源大小清单 |
| `GET /client/{fileName}.json` | 客户端特征文件 |
| `GET /wallpaper/{hoyoplay,bing,today}` | 壁纸 |
| `GET /enka/{uid}` | Enka 数据代理 |
| `GET /mgnt/am-i-banned` | 封禁状态查询（兼容新旧 UID 标识符） |
| `GET /ip`、`GET /ips` | 请求 IP 信息 |

## 成就和背包共用的客户端配置

`GET /client/AchievementFieldId_{游戏版本}.json` 按以下顺序获取配置。

1. API 最多等待 3 秒检查同名静态文件。若 JSON 结构和字段有效，且文件中可选的 `version` 与请求一致，则返回 302。静态文件已经区分国服与国际服，发布前需要核对其版本和区域归属。
2. 静态文件缺失、不可读或校验失败时，先查该版本的动态结果缓存，再依次请求三个 Yae 元数据镜像。配置了快照时，三个镜像共享 4 秒等待时间。未配置时，每个镜像最多等待 5 秒。
3. 缓存未命中且镜像均未提供匹配数据时，读取 `App__YaeMetadataPath` 指定的单份 `schicksal/metadata` 二进制快照。Extended 的 Compose 将宿主机 `./data/yae` 只读挂载到 `/var/lib/hutao/yae`，容器内路径为 `/var/lib/hutao/yae/metadata.pb`。请求参数不会改变文件路径。

镜像和快照共用[动态生成器](src/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API/Service/Yae/YaeMetadataService.cs)。元数据版本必须与请求完全一致，并且在 [`YaeRegions`](src/Snap.Hutao.Extended.API/Snap.Hutao.Extended.API/Option/AppOptions.cs) 中有该版本的映射。两个标识必须非零、互异且分别命中非空区域配置。服务端不按数字大小或文件顺序推断区服。动态响应按版本缓存一小时，ETag 按内容生成，条件请求命中返回 304。仅发现其他版本或缺少对应版本映射时返回 404。来源全部不可用或配置校验均失败时返回 502。错误响应不写入动态缓存。

游戏升级后，先核实两个发行版本的构建标识及其与新版元数据的对应关系，再更新 `App:YaeRegions:{游戏版本}:Chinese` 和 `App:YaeRegions:{游戏版本}:Oversea`。同时更新快照，重新加载 API 配置，分别验证两种区域的配置和客户端行为。单独替换快照不会为新版本补充映射。

静态文件可包含 `nativeConfig.avatarCmdId`。当前动态生成器省略这个可选字段。支持该契约的客户端仍可读取成就和背包物品。没有装备归属数据时，客户端只保留当前档案中能唯一匹配到同一装备实例的历史归属，新装备归属保持未知。旧版客户端若把此字段视为必填，需升级才能使用动态生成结果。

## 静态资源分发

客户端通过 `/static/**` 请求静态资源，服务端按 `x-hutao-quality` 选择变体后返回 302：

| 路由 | 请求头 | 跳转目标 |
|---|---|---|
| `GET /static/zip/{fileName}` | 未携带 / `Original` | `{StaticZipBaseUrl}/{fileName}` |
| `GET /static/zip/{fileName}` | `High` | `{StaticLowZipBaseUrl}/{fileName}`，默认为 `{StaticZipBaseUrl}` 同级的 `low_zip` |
| `GET /static/raw/{category}/{fileName}` | 未携带 / `Original` | `{StaticRawBaseUrl}/{category}/{fileName}` |
| `GET /static/raw/{category}/{fileName}` | `High` | `{StaticLowRawBaseUrl}/{category}/{fileName}`，默认为 `{StaticRawBaseUrl}` 同级的 `low` |
| `GET /static/size` | 无 | 读取 `{StaticSizeUrl}`，默认为 `{StaticZipBaseUrl}` 父目录下的 `size.json` |
| `GET /static/metadata/GenshinMetadata.{lang}.hutaobin` | 无 | `{StaticMetadataBaseUrl}/GenshinMetadata.{lang}.hutaobin` |
| `GET /static/metadata/GenshinMetadata.hutaobin` | 无 | `{StaticMetadataBaseUrl}/GenshinMetadata.hutaobin` |

行为说明：

- 只认 `x-hutao-quality: High`，其他值或缺省都返回原图；也接受 `?quality=High` 便于手工验证。
- 302 响应带 `Vary: x-hutao-quality`，避免中间缓存把一种变体复用给所有请求。
- `x-hutao-archive` 暂未实现（没有精简包体），保留给以后扩展。
- `/static/size` 拉不到清单时返回全 0 并记录 warning，客户端显示 `0 B`。
- `GenshinMetadata.hutaobin`（无 `{lang}` 的合并包）使用独立路由原样跳转。
- 清单由 `StaticResourceBuilder` 生成，手动上传到 `<static-host>/static/size.json`。

## 许可

MIT License。所有源文件保留原有版权头部。
