// Copyright (c) Snap.HutaoRemasteringProject. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Extended.API.Model.Response;
using Snap.Hutao.Extended.API.Model.Wallpaper;
using Snap.Hutao.Extended.API.Option;
using Swashbuckle.AspNetCore.Annotations;

namespace Snap.Hutao.Extended.API.Controller;

[Route("[controller]")]
[ApiController]
public sealed class WallpaperController(HttpClient http, IMemoryCache cache, AppOptions options, ILogger<WallpaperController> logger) : ControllerBase
{
    private const int MaxLength = 524288;

    [HttpGet("hoyoplay")]
    [SwaggerOperation(Summary = "读取原神官方启动器背景图", Description = """
        返回官方 CDN 上的启动器背景图地址。oversea 为 true 时优先使用国际服目录。
        """)]
    public async Task<IActionResult> GetHoyoplay([FromQuery] bool oversea = false, CancellationToken token = default)
    {
        List<Wallpaper> photos = await GetLaunchersAsync(oversea, token).ConfigureAwait(false);
        return Result(photos.Count == 0 ? null : photos[Random.Shared.Next(photos.Count)]);
    }

    [HttpGet("bing")]
    [SwaggerOperation(Summary = "读取必应每日图片", Description = """
        返回必应中文市场的当日图片链接及来源信息，不转发图片内容。
        """)]
    public async Task<IActionResult> GetBing(CancellationToken token = default)
    {
        List<Wallpaper> photos = await ReadAsync("bing.json", OnlineWallpaperProvider.Bing, null, token).ConfigureAwait(false);
        return Result(photos.FirstOrDefault());
    }

    [HttpGet("today")]
    [SwaggerOperation(Summary = "读取胡桃每日一图", Description = """
        从可用的原神官方背景图中按北京时间每日轮换，保留作者和原始来源。
        """)]
    public async Task<IActionResult> GetToday(CancellationToken token = default)
    {
        List<Wallpaper> photos = await GetLaunchersAsync(false, token).ConfigureAwait(false);
        int day = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime).DayNumber;
        return Result(photos.Count == 0 ? null : photos[day % photos.Count]);
    }

    private static IActionResult Result(Wallpaper? photo)
    {
        return photo is null
            ? Model.Response.Response.Fail(ReturnCode.InternalStateException, "背景图片目录暂时不可用")
            : Response<Wallpaper>.Success("OK", photo);
    }

    private async Task<List<Wallpaper>> GetLaunchersAsync(bool oversea, CancellationToken token)
    {
        List<Wallpaper> photos = await ReadLauncherAsync(oversea).ConfigureAwait(false);
        return photos.Count > 0 ? photos : await ReadLauncherAsync(!oversea).ConfigureAwait(false);

        Task<List<Wallpaper>> ReadLauncherAsync(bool international)
        {
            return international
                ? ReadAsync("launcher-os.json", OnlineWallpaperProvider.LauncherOs, true, token)
                : ReadAsync("launcher-cn.json", OnlineWallpaperProvider.LauncherCn, false, token);
        }
    }

    private async Task<List<Wallpaper>> ReadAsync(string name, string uri, bool? international, CancellationToken token)
    {
        string key = "Wallpaper:" + name;
        if (cache.TryGetValue(key, out List<Wallpaper>? hit) && hit is not null)
        {
            return hit;
        }

        try
        {
            byte[] json;
            if (!string.IsNullOrWhiteSpace(options.WallpaperDirectory))
            {
                string file = Path.Combine(options.WallpaperDirectory, name);
                if (new FileInfo(file).Length is <= 0 or > MaxLength)
                {
                    throw new InvalidDataException("Invalid wallpaper catalog size.");
                }

                json = await System.IO.File.ReadAllBytesAsync(file, token).ConfigureAwait(false);
            }
            else
            {
                using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(6));
                using HttpRequestMessage request = new(HttpMethod.Get, uri);
                request.Headers.UserAgent.ParseAdd(international.HasValue ? OnlineWallpaperProvider.LauncherAgent : "HutaoUE/2.1");
                using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await response.Content.LoadIntoBufferAsync(MaxLength, deadline.Token).ConfigureAwait(false);
                json = await response.Content.ReadAsByteArrayAsync(deadline.Token).ConfigureAwait(false);
            }

            using JsonDocument document = JsonDocument.Parse(json);
            List<Wallpaper> photos = international.HasValue
                ? OnlineWallpaperProvider.ReadLauncher(document.RootElement, international.Value)
                : OnlineWallpaperProvider.ReadBing(document.RootElement) is { } photo ? [photo] : [];
            if (photos.Count > 0)
            {
                cache.Set(key + ":last", photos, TimeSpan.FromHours(36));
                return cache.Set(key, photos, TimeSpan.FromMinutes(10));
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning("Cannot read wallpaper directory {Catalog} ({Failure})", name, ex.GetType().Name);
        }

        token.ThrowIfCancellationRequested();
        return cache.Set(key, cache.Get<List<Wallpaper>>(key + ":last") ?? [], TimeSpan.FromMinutes(1));
    }
}
