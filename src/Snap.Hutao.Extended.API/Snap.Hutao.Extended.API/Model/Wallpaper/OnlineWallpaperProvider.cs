// Copyright (c) SnapHutaoExtended. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Extended.API.Model.Wallpaper;

internal static class OnlineWallpaperProvider
{
    internal const string LauncherCn = "https://hyp-api.mihoyo.com/hyp/hyp-connect/api/getAllGameBasicInfo?launcher_id=jGHBHlcOq1&language=zh-cn&game_id=1Z8W5NHUQb";
    internal const string LauncherOs = "https://sg-hyp-api.hoyoverse.com/hyp/hyp-connect/api/getAllGameBasicInfo?launcher_id=VYTpXlbWo8&game_id=gopR6Cufr3&language=zh-cn";
    internal const string Bing = "https://www.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=zh-CN";
    internal const string LauncherAgent = "HYPContainer/1.1.4.133";

    public static Wallpaper? ReadBing(JsonElement document)
    {
        if (!TryGet(document, "images", out JsonElement images) || images.ValueKind is not JsonValueKind.Array || images.GetArrayLength() == 0)
        {
            return null;
        }

        JsonElement image = images[0];
        Uri root = new("https://www.bing.com/");
        if (!Uri.TryCreate(root, Text(image, "url"), out Uri? url) || !IsBing(url) || url.AbsolutePath != "/th" || !url.Query.StartsWith("?id=", StringComparison.Ordinal))
        {
            return null;
        }

        Uri source = Uri.TryCreate(root, Text(image, "copyrightlink"), out Uri? attribution) && IsBing(attribution) ? attribution : root;
        return new()
        {
            Url = url.AbsoluteUri,
            SourceUrl = source.AbsoluteUri,
            Author = Text(image, "copyright") ?? "Bing",
            Uploader = "Bing",
        };
    }

    public static List<Wallpaper> ReadLauncher(JsonElement document, bool oversea)
    {
        List<Wallpaper> results = [];
        if (!TryGet(document, "data", out JsonElement payload) || !TryGet(payload, "game_info_list", out JsonElement items) || items.ValueKind is not JsonValueKind.Array)
        {
            return results;
        }

        string biz = oversea ? "hk4e_global" : "hk4e_cn";
        foreach (JsonElement item in items.EnumerateArray())
        {
            if (!TryGet(item, "game", out JsonElement game) || Text(game, "biz") != biz
                || !TryGet(item, "backgrounds", out JsonElement backgrounds) || backgrounds.ValueKind is not JsonValueKind.Array)
            {
                continue;
            }

            foreach (JsonElement candidate in backgrounds.EnumerateArray())
            {
                if (!TryGet(candidate, "background", out JsonElement picture)
                    || !Uri.TryCreate(Text(picture, "url"), UriKind.Absolute, out Uri? url) || !IsSecure(url)
                    || url.Host is not ("launcher-webstatic.mihoyo.com" or "launcher-webstatic.hoyoverse.com")
                    || !url.AbsolutePath.StartsWith("/launcher-public/", StringComparison.OrdinalIgnoreCase)
                    || System.IO.Path.GetExtension(url.AbsolutePath).ToLowerInvariant() is not (".webp" or ".jpeg" or ".jpg" or ".png"))
                {
                    continue;
                }

                results.Add(new()
                {
                    Url = url.AbsoluteUri,
                    SourceUrl = oversea ? "https://hoyoplay.hoyoverse.com/" : "https://ys.mihoyo.com/",
                    Author = oversea ? "HoYoverse" : "miHoYo",
                    Uploader = "HoYoPlay",
                });
            }
        }

        return results;
    }

    private static bool IsSecure(Uri url) => url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && string.IsNullOrEmpty(url.UserInfo);

    private static bool IsBing(Uri url) => IsSecure(url) && url.Host is "www.bing.com" or "cn.bing.com";

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        return element.ValueKind is JsonValueKind.Object && element.TryGetProperty(name, out value);
    }

    private static string? Text(JsonElement element, string name)
    {
        return TryGet(element, name, out JsonElement value) && value.ValueKind is JsonValueKind.String ? value.GetString() : null;
    }
}
