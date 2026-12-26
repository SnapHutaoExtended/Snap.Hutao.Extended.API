# Snap.Hutao.Extended 公共 API 部署

公共 API 使用 .NET 10，示例容器监听 8080。反向代理把 `/git-repository/`、`/static/`、`/client/`、`/enka/`、`/patch/`、`/wallpaper/`、`/mgnt/`、`/_assets/`、`/ip`、`/ips` 和 `/healthz/api` 转发到本机映射的 API 端口。Git 克隆需要允许 `/_assets/git/Snap.Metadata.git/git-upload-pack` 的 POST 请求。

| 环境变量 | 用途 |
| --- | --- |
| `ConnectionStrings__ApiMysql8` | 指向 Snap.Hutao.Extended 云服务使用的主 MySQL 数据库 |
| `App__JwtRaw` | 与云服务共享的 JWT 签名密钥 |
| `App__JwtIssuer` | JWT 签发者，默认 `hutao.dakang233.com` |
| `App__PublicBaseUrl` | 对客户端发布的 HTTPS 地址，默认 `https://hutao.dakang233.com` |
| `App__ForwardedProxyAddress` | 发起上游请求的反向代理 IP |
| `App__AssetPath` | 挂载后由 `/_assets/` 提供的资源目录，示例路径 `/app/assets` |
| `App__MetadataGitDirectory` | 独立挂载的裸 Git 仓库，示例路径 `/app/metadata.git` |
| `App__GitExecutable` | Git 可执行文件。离线镜像已设为 `/opt/git/snap-furina-git` |

`Dockerfile.runtime` 从 `publish/` 复制 .NET 发布产物，并从 `debs/` 提取 Ubuntu Noble 的 Git 及两个运行库。镜像构建校验包哈希并执行一次 `git upload-pack`。普通联网构建仍可使用源码目录下的 Dockerfile。

## 资源和版本发布

- `prepare-metadata.py <Snap.Metadata 源码> <资源目录> <裸仓库目录>` 从指定源码的 `HEAD` 发布 JSON 和 Git 快照。Git 克隆地址固定为 `/_assets/git/Snap.Metadata.git`。JSON 在 `/_assets/metadata/Genshin/{locale}/{file}` 下。
- `prepare-cached-images.py <现有 ImageCache> <Snap.Metadata 源码> <客户端应用源码> <资源目录>` 根据客户端既有缓存键找回 PNG，生成 ZIP 和首次下载大小清单。可以重复传入 `--additional-cache` 与 `--additional-metadata`，补充旧版缓存和旧 CHS 元数据目录。实际内容取决于本地缓存。
- 将签名的安装描述文件和安装包放入资源目录。客户端描述文件地址为 `/_assets/Snap.Hutao.Extended.appinstaller`。
- `/patch/hutao` 读取主库的 `hutao_package_informations`。发布记录需要安装包类型、版本、SHA-256、HTTPS 下载地址和发布时间。应在签名完成后计算哈希。

`/healthz/api` 用于确认 API 进程已响应。用 `/git-repository/all` 验证元数据目录，使用 `/patch/hutao` 和云服务的正常业务请求确认数据库连接。


## 更新通道

`/patch/hutao?channel=extended` 返回 Extended MSIX，加 `&type=installer` 获取安装器。浏览器默认使用 Extended。旧客户端的无通道请求和显式 `channel=furina` 保持原包身份。上线时先分别校验签名和 SHA-256，再登记包记录。保留原有 App Installer 清单，避免跨包身份更新。
