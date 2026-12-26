// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.API.Option;

public sealed class AppOptions
{
    public string JwtRaw { get; set; } = default!;

    public string JwtIssuer { get; set; } = "hutao.dakang233.com";

    public string PublicBaseUrl { get; set; } = "https://hutao.dakang233.com";

    public string? ForwardedProxyAddress { get; set; }

    public string? AssetPath { get; set; }

    public string GitExecutable { get; set; } = "git";

    public string? MetadataGitDirectory { get; set; }

    public string RedisAddress { get; set; } = default!;

    public string StaticRawBaseUrl { get; set; } = default!;

    public string StaticZipBaseUrl { get; set; } = default!;

    public string StaticClientBaseUrl { get; set; } = default!;

    public string StaticLowRawBaseUrl { get; set; } = default!;

    public string StaticLowZipBaseUrl { get; set; } = default!;

    public string StaticSizeUrl { get; set; } = default!;

    public string StaticMetadataBaseUrl { get; set; } = default!;
}
