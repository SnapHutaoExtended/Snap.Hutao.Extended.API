// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Extended.API.Option;

public sealed class AppOptions
{
    public string JwtRaw { get; set; } = default!;

    public string JwtIssuer { get; set; } = "hutao.dakang233.com";

    public string StaticOrigin { get; set; } = "https://static-hutao.dakang233.com";

    public string? ForwardedProxyAddress { get; set; }

    public string? WallpaperDirectory { get; set; }

    public string RedisAddress { get; set; } = default!;

    public string StaticRawBaseUrl { get; set; } = default!;

    public string StaticZipBaseUrl { get; set; } = default!;

    public string StaticClientBaseUrl { get; set; } = default!;

    public string? YaeMetadataPath { get; set; }

    // Yae labels each build by the checksum of the executable header. The keys
    // are not region ordinals. Only publish a pair verified for this release.
    public Dictionary<string, YaeRegionPair> YaeRegions { get; set; } = new(StringComparer.Ordinal)
    {
        ["7.3.0"] = new() { Chinese = 3588107126U, Oversea = 468201003U },
    };

    public string StaticLowRawBaseUrl { get; set; } = default!;

    public string StaticLowZipBaseUrl { get; set; } = default!;

    public string StaticSizeUrl { get; set; } = default!;

    public string StaticMetadataBaseUrl { get; set; } = default!;
}
