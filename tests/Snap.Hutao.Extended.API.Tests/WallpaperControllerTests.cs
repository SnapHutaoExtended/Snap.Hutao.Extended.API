// Copyright (c) SnapHutaoExtended. All rights reserved.
// Licensed under the MIT license.

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Snap.Hutao.Extended.API.Controller;
using Snap.Hutao.Extended.API.Model.Response;
using Snap.Hutao.Extended.API.Model.Wallpaper;
using System.Net;
using Xunit;

namespace Snap.Hutao.Extended.API.Tests;

public sealed class WallpaperControllerTests
{
    [Fact]
    public async Task LauncherChoosesCorrectGameAndBingPreservesAttribution()
    {
        using var client = new HttpClient(new Sources());
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var controller = new WallpaperController(client, cache, new(), NullLogger<WallpaperController>.Instance);
        Wallpaper cn = Picture(await controller.GetHoyoplay());
        Assert.Equal("https://launcher-webstatic.mihoyo.com/launcher-public/a.webp", cn.Url);
        Assert.Equal("https://launcher-webstatic.hoyoverse.com/launcher-public/b.webp", Picture(await controller.GetHoyoplay(true)).Url);
        Assert.Equal(cn.Url, Picture(await controller.GetToday()).Url);
        Wallpaper daily = Picture(await controller.GetBing());
        Assert.Equal("https://www.bing.com/th?id=OHR.Sample.jpg", daily.Url);
        Assert.Equal("https://www.bing.com/search?q=source", daily.SourceUrl);
        Assert.Equal("sample credit", daily.Author);
    }

    [Fact]
    public async Task InvalidFeedsFailAsBusinessErrorsAndRetainLastGoodResult()
    {
        using var client = new HttpClient(new Sources());
        using var cache = new MemoryCache(new MemoryCacheOptions());
        DirectoryInfo directory = Directory.CreateTempSubdirectory("hutao-wall-");
        try
        {
            var controller = new WallpaperController(client, cache, new() { WallpaperDirectory = directory.FullName }, NullLogger<WallpaperController>.Instance);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "launcher-cn.json"), Sources.Cn);
            Wallpaper last = Picture(await controller.GetToday());
            cache.Remove("Wallpaper:launcher-cn.json");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "launcher-cn.json"), "{");
            Assert.Equal(last.Url, Picture(await controller.GetToday()).Url);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "bing.json"), """{"images":[{"url":"//example.com/th?id=example"}]}""");
            Response error = Assert.IsType<Response>(Assert.IsType<JsonResult>(await controller.GetBing()).Value);
            Assert.NotEqual(ReturnCode.Success, error.RetCode);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Wallpaper Picture(IActionResult result)
    {
        return Assert.IsType<Response<Wallpaper>>(Assert.IsType<JsonResult>(result).Value).Data!;
    }

    private sealed class Sources : HttpMessageHandler
    {
        public const string Cn = """
            {"data":{"game_info_list":[
            {"game":{"biz":"other"},"backgrounds":[]},
            {"game":{"biz":"hk4e_cn"},"backgrounds":[
             {"background":{"url":"http://launcher-webstatic.mihoyo.com/launcher-public/wrong.webp"}},
             {"background":{"url":"https://example.com/launcher-public/wrong.webp"}},
             {"background":{"url":"https://launcher-webstatic.mihoyo.com/launcher-public/a.webp"}}]}]}}
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string json = request.RequestUri!.Host switch
            {
                "hyp-api.mihoyo.com" => Cn,
                "sg-hyp-api.hoyoverse.com" => Cn.Replace("hk4e_cn", "hk4e_global").Replace("mihoyo.com", "hoyoverse.com").Replace("a.webp", "b.webp"),
                "www.bing.com" => """{"images":[{"url":"/th?id=OHR.Sample.jpg","copyright":"sample credit","copyrightlink":"/search?q=source"}]}""",
                _ => throw new InvalidOperationException(),
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
