// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Extended.API.Option;
using Snap.Hutao.Extended.API.Service.Yae;
using Swashbuckle.AspNetCore.Annotations;
using System.Net;
using System.Security.Cryptography;

namespace Snap.Hutao.Extended.API.Controller;

[Route("client")]
[ApiController]
public class ClientController : ControllerBase
{
    private const string AchievementFieldIdPrefix = "AchievementFieldId_";
    private const string FeatureCachePrefix = "Client.Feature";

    private readonly AppOptions appOptions;
    private readonly IMemoryCache memoryCache;
    private readonly HttpClient httpClient;
    private readonly YaeMetadataService yaeMetadataService;
    private readonly ILogger<ClientController> logger;

    public ClientController(AppOptions appOptions, IMemoryCache memoryCache, HttpClient httpClient, YaeMetadataService yaeMetadataService, ILogger<ClientController> logger)
    {
        this.appOptions = appOptions;
        this.memoryCache = memoryCache;
        this.httpClient = httpClient;
        this.yaeMetadataService = yaeMetadataService;
        this.logger = logger;
    }

    [HttpGet("{fileName}.json")]
    [SwaggerOperation(
        Summary = "Serve a client feature file under /client, e.g. AchievementFieldId_{gameVersion}.json",
        Description = "Redirect to the static CDN when available. For missing, invalid or unreachable achievement files, " +
            "try the matching Yae metadata and cache the validated result for an hour. Return 404 for an unsupported " +
            "game version and 502 when the upstream sources are unavailable.")]
    public async Task<IActionResult> GetClientFileAsync(string fileName, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string? version = null;
        if (fileName.StartsWith(AchievementFieldIdPrefix, StringComparison.Ordinal))
        {
            version = fileName[AchievementFieldIdPrefix.Length..];
            if (!Version.TryParse(version, out Version? parsed) || parsed.ToString() != version)
            {
                return NotFound();
            }
        }

        string staticUrl = $"{appOptions.StaticClientBaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(fileName)}.json";
        if (await HasUsableStaticFileAsync(staticUrl, version, token).ConfigureAwait(false))
        {
            return Redirect(staticUrl);
        }

        if (version is null)
        {
            return StatusCode(StatusCodes.Status502BadGateway);
        }

        string cacheKey = $"{FeatureCachePrefix}.{fileName}";
        if (!memoryCache.TryGetValue(cacheKey, out string? json))
        {
            try
            {
                json = await yaeMetadataService.GetAchievementFieldIdJsonAsync(version, token).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                return StatusCode(StatusCodes.Status502BadGateway);
            }

            if (json is null)
            {
                return NotFound();
            }

            memoryCache.Set(cacheKey, json, TimeSpan.FromHours(1));
        }

        return ReturnJson(json!);
    }

    private async Task<bool> HasUsableStaticFileAsync(string url, string? version, CancellationToken token)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }

            response.EnsureSuccessStatusCode();
            if (version is null)
            {
                return true;
            }

            // A CDN error page can arrive as HTTP 200. Never redirect a feature request to it.
            await response.Content.LoadIntoBufferAsync(128 * 1024, timeout.Token).ConfigureAwait(false);
            byte[] body = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            using JsonDocument document = JsonDocument.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                (root.TryGetProperty("version", out JsonElement tag) && (tag.ValueKind != JsonValueKind.String || !tag.ValueEquals(version))) ||
                root.Deserialize<AchievementFieldId>()?.IsValid() != true)
            {
                throw new InvalidDataException("Incomplete or mismatched static feature file.");
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException or JsonException)
        {
            token.ThrowIfCancellationRequested();
            logger.LogWarning("Static feature request failed with {Error} (HTTP {Status}).", ex.GetType().Name, (int?)(ex as HttpRequestException)?.StatusCode);
            return false;
        }
    }

    private IActionResult ReturnJson(string json)
    {
        string etag = $"\"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)))}\"";
        Response.Headers.ETag = etag;
        Response.Headers.CacheControl = "public, max-age=3600";

        if (Request.GetTypedHeaders().IfNoneMatch?.Any(value => value.Tag == etag || value.Tag == "*") == true)
        {
            Response.StatusCode = StatusCodes.Status304NotModified;
            return new EmptyResult();
        }

        return Content(json, "application/json");
    }
}
