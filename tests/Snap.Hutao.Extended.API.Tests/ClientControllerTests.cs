// Copyright (c) SnapHutaoExtended. All rights reserved.
// Licensed under the MIT license.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Snap.Hutao.Extended.API.Controller;
using Snap.Hutao.Extended.API.Option;
using Snap.Hutao.Extended.API.Service.Yae;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Snap.Hutao.Extended.API.Tests;

public sealed class ClientControllerTests : IDisposable
{
    private const string FileName = "AchievementFieldId_1.2.3";
    private readonly MemoryCache cache = new(new MemoryCacheOptions());
    private readonly Responses responses = new();
    private readonly AppOptions options = new() { StaticClientBaseUrl = "https://static.invalid/client" };
    private readonly HttpClient client;

    public ClientControllerTests()
    {
        options.YaeRegions["1.2.3"] = new() { Chinese = 2, Oversea = 1 };
        client = new(responses);
    }

    [Fact]
    public async Task VerifiedBuildsSelectRegionsRegardlessOfNumericOrder()
    {
        using var fixture = Metadata("1.2.3");
        var bytes = await fixture.Content.ReadAsByteArrayAsync();
        bytes[^1] = 7;
        responses.Mirror = _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        var response = Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
        var regions = JsonNode.Parse(response.Content!)!["nativeConfig"]!["methodRva"]!;
        Assert.Equal(7, regions["chinese"]!["doCmd"]!.GetValue<int>());
        Assert.Equal(1, regions["oversea"]!["doCmd"]!.GetValue<int>());
    }

    [Fact]
    public async Task UnknownRegionPairDoesNotGuessFromOrder()
    {
        options.YaeRegions.Clear();
        Assert.IsType<NotFoundResult>(await Controller().GetClientFileAsync(FileName, default));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 3)]
    public async Task InvalidOrMissingBuildIsRejected(uint chinese, uint oversea)
    {
        options.YaeRegions["1.2.3"] = new() { Chinese = chinese, Oversea = oversea };
        var response = Assert.IsType<StatusCodeResult>(await Controller().GetClientFileAsync(FileName, default));
        Assert.Equal(502, response.StatusCode);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(403)]
    [InlineData(503)]
    [InlineData(200)]
    [InlineData(-1)]
    [InlineData(-2)]
    public async Task MissingOrUnusableStaticFileFallsBackToMatchingMetadata(int status)
    {
        responses.Static = () => status switch
        {
            -1 => throw new HttpRequestException(),
            -2 => throw new TaskCanceledException(),
            _ => new((HttpStatusCode)status) { Content = new StringContent("<html>unavailable</html>") },
        };
        var action = await Controller().GetClientFileAsync(FileName, default);
        var content = Assert.IsType<ContentResult>(action);
        using var json = JsonDocument.Parse(content.Content!);
        var native = json.RootElement.GetProperty("nativeConfig");
        Assert.True(native.GetProperty("achievementCmdId").GetUInt32() > 0);
        Assert.True(native.GetProperty("storeCmdId").GetUInt32() > 0);
        Assert.False(native.TryGetProperty("avatarCmdId", out _));
        Assert.Equal(1, responses.MirrorCalls);
    }

    [Fact]
    public async Task StaleAndMalformedMirrorsDoNotHideAValidLaterMirror()
    {
        responses.Mirror = call => call switch
        {
            1 => Metadata("1.2.2"),
            2 => new(HttpStatusCode.OK) { Content = new ByteArrayContent([0xff]) },
            _ => Metadata("1.2.3"),
        };
        Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
        Assert.Equal(3, responses.MirrorCalls);
    }

    [Fact]
    public async Task UnsupportedVersionNeverReturnsAnotherVersionsData()
    {
        responses.Mirror = _ => Metadata("1.2.1");
        Assert.IsType<NotFoundResult>(await Controller().GetClientFileAsync(FileName, default));
    }

    [Fact]
    public async Task AllMirrorsUnusableReturnBadGatewayAndAllowRetry()
    {
        responses.Mirror = _ => new(HttpStatusCode.BadGateway);
        var error = Assert.IsType<StatusCodeResult>(await Controller().GetClientFileAsync(FileName, default));
        Assert.Equal(StatusCodes.Status502BadGateway, error.StatusCode);
        responses.Mirror = _ => Metadata("1.2.3");
        Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
    }

    [Fact]
    public async Task CacheAndValidatorReferToTheSameJson()
    {
        var first = Controller();
        Assert.IsType<ContentResult>(await first.GetClientFileAsync(FileName, default));
        var tag = first.Response.Headers.ETag.ToString();
        Assert.NotEmpty(tag);
        Assert.NotEqual("\"1.2.3\"", tag);
        var second = Controller();
        second.Request.Headers.IfNoneMatch = tag;
        Assert.IsType<EmptyResult>(await second.GetClientFileAsync(FileName, default));
        Assert.Equal(StatusCodes.Status304NotModified, second.Response.StatusCode);
        Assert.Equal(1, responses.MirrorCalls);
    }

    [Fact]
    public async Task StaticFileWithOptionalAvatarRetainsPrecedence()
    {
        var generated = Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
        var json = JsonNode.Parse(generated.Content!)!;
        json["nativeConfig"]!["avatarCmdId"] = 3;
        responses.Static = () => new(HttpStatusCode.OK) { Content = new StringContent(json.ToJsonString()) };
        var result = Assert.IsType<RedirectResult>(await Controller().GetClientFileAsync(FileName, default));
        Assert.Equal($"https://static.invalid/client/{FileName}.json", result.Url);
        Assert.Equal(1, responses.MirrorCalls);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("emptyRegion")]
    [InlineData("duplicate")]
    [InlineData("missing")]
    public async Task InvalidStaticConfigurationsAreNeverRedirected(string problem)
    {
        var generated = Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
        var json = JsonNode.Parse(generated.Content!)!;
        switch (problem)
        {
            case "version":
                json["version"] = "1.2.2";
                break;
            case "emptyRegion":
                var region = json["nativeConfig"]!["methodRva"]!["chinese"]!.AsObject();
                foreach (string field in region.Select(pair => pair.Key).ToArray()) region[field] = 0;
                break;
            case "duplicate":
                json["status"] = json["id"]!.DeepClone();
                break;
            case "missing":
                json.AsObject().Remove("finishTimestamp");
                break;
        }
        responses.Static = () => new(HttpStatusCode.OK) { Content = new StringContent(json.ToJsonString()) };
        Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
    }

    [Fact]
    public async Task OnlyMatchingSnapshotCanReplaceFailedOnlineSources()
    {
        responses.Static = () => throw new HttpRequestException();
        responses.Mirror = _ => throw new HttpRequestException();
        string path = Path.GetTempFileName();
        try
        {
            options.YaeMetadataPath = path;
            using var fixture = Metadata("1.2.3");
            var bytes = await fixture.Content.ReadAsByteArrayAsync();
            await File.WriteAllBytesAsync(path, bytes);
            Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
            Assert.Equal(3, responses.MirrorCalls);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
            Assert.IsType<NotFoundResult>(await Controller().GetClientFileAsync("AchievementFieldId_1.2.4", default));
            Assert.Equal(6, responses.MirrorCalls);
            File.Delete(path);
            Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
            Assert.Equal(6, responses.MirrorCalls);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SharedOnlineTimeoutDoesNotCancelLocalFallback()
    {
        string path = Path.GetTempFileName();
        try
        {
            options.YaeMetadataPath = path;
            using var fixture = Metadata("1.2.3");
            await File.WriteAllBytesAsync(path, await fixture.Content.ReadAsByteArrayAsync());
            responses.BlockMirrors = true;
            var request = Controller().GetClientFileAsync(FileName, default);
            Assert.IsType<ContentResult>(await request.WaitAsync(TimeSpan.FromSeconds(8)));
            Assert.Equal(1, responses.MirrorCalls);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SnapshotWithEmptyRegionFailsValidationAndIsNotCached()
    {
        responses.Mirror = _ => new(HttpStatusCode.ServiceUnavailable);
        string path = Path.GetTempFileName();
        try
        {
            options.YaeMetadataPath = path;
            using var fixture = Metadata("1.2.3");
            var bytes = await fixture.Content.ReadAsByteArrayAsync();
            bytes[^1] = 0;
            await File.WriteAllBytesAsync(path, bytes);
            var error = Assert.IsType<StatusCodeResult>(await Controller().GetClientFileAsync(FileName, default));
            Assert.Equal(502, error.StatusCode);
            bytes[^1] = 1;
            await File.WriteAllBytesAsync(path, bytes);
            Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task MalformedVersionDoesNotTriggerAnyRequest()
    {
        responses.Static = () => throw new InvalidOperationException();
        Assert.IsType<NotFoundResult>(await Controller().GetClientFileAsync("AchievementFieldId_invalid", default));
        Assert.Equal(0, responses.MirrorCalls);
    }

    [Fact]
    public async Task OtherFeaturesKeepStaticRedirect()
    {
        responses.Static = () => new(HttpStatusCode.OK);
        var result = Assert.IsType<RedirectResult>(await Controller().GetClientFileAsync("Other", default));
        Assert.Equal("https://static.invalid/client/Other.json", result.Url);
        Assert.Equal(0, responses.MirrorCalls);
    }

    [Fact]
    public async Task CallerCancellationDuringMirrorFetchIsNotConvertedToAnErrorOrRetry()
    {
        using var token = new CancellationTokenSource();
        responses.Mirror = _ =>
        {
            token.Cancel();
            throw new OperationCanceledException(token.Token);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Controller().GetClientFileAsync(FileName, token.Token));
        Assert.Equal(1, responses.MirrorCalls);
    }

    [Fact]
    public async Task RejectedSnapshotDoesNotMaskOnlineVersionMismatchOrFailure()
    {
        options.YaeMetadataPath = "relative.pb";
        responses.Mirror = _ => Metadata("1.2.1");
        Assert.IsType<NotFoundResult>(await Controller().GetClientFileAsync(FileName, default));
        responses.Mirror = _ => new(HttpStatusCode.ServiceUnavailable);
        var result = Assert.IsType<StatusCodeResult>(await Controller().GetClientFileAsync(FileName, default));
        Assert.Equal(StatusCodes.Status502BadGateway, result.StatusCode);
    }

    [Fact]
    public async Task OversizedStaticResponseAndTruncatedMetadataAreIgnored()
    {
        responses.Static = () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[(128 * 1024) + 1]) };
        responses.Mirror = call => call switch
        {
            1 => new(HttpStatusCode.OK) { Content = new ByteArrayContent([10, 6, 49, 46]) },
            2 => new(HttpStatusCode.OK) { Content = new ByteArrayContent([9, 1]) },
            _ => Metadata("1.2.3"),
        };
        Assert.IsType<ContentResult>(await Controller().GetClientFileAsync(FileName, default));
        Assert.Equal(3, responses.MirrorCalls);
    }

    [Fact]
    public async Task CancellationPropagatesWithoutFallback()
    {
        using var token = new CancellationTokenSource();
        token.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Controller().GetClientFileAsync(FileName, token.Token));
        Assert.Equal(0, responses.MirrorCalls);
    }

    public void Dispose()
    {
        client.Dispose();
        cache.Dispose();
    }

    private ClientController Controller() => new(options, cache, client,
        new YaeMetadataService(client, options, NullLogger<YaeMetadataService>.Instance), NullLogger<ClientController>.Instance)
    {
        ControllerContext = new() { HttpContext = new DefaultHttpContext() },
    };

    // Synthetic protobuf. The two regional entries have no live game data.
    private static HttpResponseMessage Metadata(string version)
    {
        byte[] data =
        [
            10, (byte)version.Length, .. Encoding.ASCII.GetBytes(version),
            34, 10, 8, 1, 16, 2, 24, 3, 32, 4, 40, 5,
            42, 20, 8, 1, 16, 2, 82, 6, 8, 1, 18, 2, 8, 1, 82, 6, 8, 2, 18, 2, 8, 1,
        ];
        return new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
    }

    private sealed class Responses : HttpMessageHandler
    {
        internal int MirrorCalls { get; private set; }
        internal bool BlockMirrors { get; set; }
        internal Func<HttpResponseMessage> Static { get; set; } = () => new(HttpStatusCode.NotFound);
        internal Func<int, HttpResponseMessage> Mirror { get; set; } = _ => Metadata("1.2.3");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.RequestUri!.Host == "static.invalid") return Static();
            MirrorCalls++;
            if (BlockMirrors) await Task.Delay(Timeout.Infinite, cancellationToken);
            return Mirror(MirrorCalls);
        }
    }
}
