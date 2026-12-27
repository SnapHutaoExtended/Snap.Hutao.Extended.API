# Snap.Hutao.Extended 公共 API 部署

.NET 10 服务在容器内监听 8080。本机部署时可将 API 仅绑定到回环地址，并让 Nginx 将 API 请求转发到该地址。`/healthz/api` 提供进程检查。认证、动态壁纸查询、Enka、按版本生成客户端配置等接口仍由服务端处理。

| 环境变量 | 用途 |
| --- | --- |
| `ConnectionStrings__ApiMysql8` | 与[胡桃云服务端](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server)共享的主 MySQL 数据库 |
| `App__JwtRaw` | 与云服务共享的 JWT 签名密钥 |
| `App__JwtIssuer` | 签发者，默认 `hutao.dakang233.com` |
| `App__StaticOrigin` | 公共 R2 域名，默认 `https://static-hutao.dakang233.com` |
| `App__YaeMetadataPath` | 可选的只读 Yae Protobuf 快照绝对路径，例如 `/var/lib/hutao/yae/metadata` |
| `App__ForwardedProxyAddress` | 可信的反向代理地址 |

用 `Dockerfile.runtime` 打包 `publish/` 下的 .NET 发布产物。运行时使用非特权用户，无需安装 Git、挂载裸仓库或挂载安装包和图片。反向代理和容器配置可参考 [Extended 部署示例](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Deployment/tree/main/deploy)。

## 静态资源和元数据

容器访问外部元数据源不稳定时，可将已核对来源和游戏版本的 `schicksal/metadata` 二进制文件只读挂载至 `wwwroot` 外，并将 `App__YaeMetadataPath` 设为容器内文件的绝对路径。API 只在在线来源和缓存无匹配结果时读取这个文件，不会向文件写入数据。静态请求最多等待 3 秒。配置快照后，三个在线镜像共享 4 秒等待时间。更新时检查容器内的文件确已替换，避免单文件挂载仍指向旧文件。动态生成结果缓存一小时，若需立即替换同版本的缓存内容，重启 API 后重新验证响应。

- `prepare-metadata.py <已检出的 Snap.Metadata> <临时目录> <新建的裸仓库路径>` 从当前提交导出公开快照。在发布前核对 JSON、README 与许可证。将快照中的 `metadata/` 按相对路径上传到 R2 的 `static/metadata/`。旧版 Git 从 [Snap.Metadata](https://github.com/SnapHutaoExtended/Snap.Metadata) 同步。已发布的 Git 主分支按正常提交推进，保留历史。
- `prepare-cached-images.py <ImageCache> <Snap.Metadata> <客户端源码> <临时目录>` 通过图片 URL 的缓存键查找 PNG，可传入 `--additional-cache` 和 `--additional-metadata` 补充其他版本。客户端源码参数指向客户端仓库中的 `src/Snap.Hutao.Extended/Snap.Hutao.Extended`。打包后用 [StaticResource.cs](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended/blob/main/src/Snap.Hutao.Extended/Snap.Hutao.Extended/ViewModel/Guide/StaticResource.cs) 核对实际启用的资源类别。仅将已验证的 PNG、ZIP 和大小清单上传到 R2。
- 客户端仓库中的 [Snap.Hutao.Extended.MetadataPublisher](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended/blob/main/tools/Snap.Hutao.Extended.MetadataPublisher/README.md) 生成按语言划分的二进制元数据和合并包。胡桃云另用 [JSON 快照](https://github.com/SnapHutaoExtended/Snap.Hutao.Extended.Server#server-metadata-snapshots)刷新数据库，API 容器无需读取该快照。

## 入口与更新通道

新版直接读取 `https://static-hutao.dakang233.com/patch/hutao.json` 和 `/patch/installer.json`。旧版的 `/patch/hutao`、`/git-repository/all` 和资源路径由 Cloudflare Worker 兼容，Git 只允许读取公开的 Snap.Metadata 仓库。直连 API 时元数据和图片接口仍指向静态站，Git 使用 307 跳转到 GitHub。

更新前核对文件签名、SHA-256 和包身份，然后发布二进制文件，最后发布描述文件和更新清单。将相同的版本和 R2 地址登记到主库的 `hutao_package_informations`，供 API 的兼容接口使用。`channel=extended` 和 `channel=furina` 分别对应自己的 Windows 包身份，`type=installer` 用于获取安装器。保留原有安装描述文件，以支持各自的更新路径。

## 壁纸目录

新版客户端优先直连米哈游、HoYoverse 或必应。旧客户端和「胡桃每日一图」仍可使用三个公开接口。API 只返回图片链接、作者和来源。每日一图按北京时间从原神官方启动器背景中轮换。默认直接请求上游，代码不会向上游传递账号信息。

容器无法访问上游而 Windows 宿主机可以访问时，可用可选的 [目录服务](WallpaperFeed/WallpaperFeed.cs)。它每小时刷新三份公开 JSON，失败后五分钟重试，保留上一份可用文件。服务不监听端口，不代理图片，也不使用邮件服务的转发设置。

1. 在安装了 .NET Framework 4.8 的 Windows 主机执行 `./WallpaperFeed/Build.ps1 -OutputDirectory C:\Hutao\wallpaper-feed`，按本地发布流程签名。程序目录与数据目录分开。
2. 新建数据目录，例如 `C:\Hutao\data\wallpapers`。在程序目录执行 `./Snap.Hutao.Extended.WallpaperFeed.exe C:\Hutao\data\wallpapers --once`，确认生成 `launcher-cn.json`、`launcher-os.json` 和 `bing.json`。
3. 以低权限账户注册名为 `Snap.Hutao.Extended.WallpaperFeed` 的 Windows 服务。启动命令为程序绝对路径加数据目录绝对路径，不带 `--once`。仅授予服务对程序目录的读取执行权限和数据目录的修改权限。
4. 将数据目录只读挂载至 API 容器，将 `App__WallpaperDirectory` 设为容器内路径。依次检查 `/wallpaper/hoyoplay`、`/wallpaper/hoyoplay?oversea=true`、`/wallpaper/bing` 和 `/wallpaper/today` 的 `data.url`。恢复直连时清空此配置并重建 API 容器。
