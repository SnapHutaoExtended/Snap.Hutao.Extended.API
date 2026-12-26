// Copyright (c) FurinaChronicle. All rights reserved.
// Licensed under the MIT license.

using Microsoft.AspNetCore.RateLimiting;
using Snap.Hutao.API.Option;

namespace Snap.Hutao.API.Controller;

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting("metadata-git")]
[Route("_assets/git/Snap.Metadata.git")]
public sealed class MetadataGitController : ControllerBase
{
    public const string RepositoryPath = "/_assets/git/Snap.Metadata.git";

    private const string AdvertiseType = "application/x-git-upload-pack-advertisement";
    private const string RequestType = "application/x-git-upload-pack-request";
    private const string ResultType = "application/x-git-upload-pack-result";
    private const int RequestLimit = 1024 * 1024;

    private readonly AppOptions options;
    private readonly ILogger<MetadataGitController> logger;

    public MetadataGitController(AppOptions options, ILogger<MetadataGitController> logger)
    {
        this.options = options;
        this.logger = logger;
    }

    [HttpGet("info/refs")]
    public async Task AdvertiseAsync([FromQuery] string? service, CancellationToken token)
    {
        if (service is not "git-upload-pack")
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await RunUploadPackAsync(advertise: true, Stream.Null, token);
    }

    [HttpPost("git-upload-pack")]
    [RequestSizeLimit(RequestLimit)]
    public async Task FetchAsync(CancellationToken token)
    {
        if (!string.Equals(Request.ContentType, RequestType, StringComparison.OrdinalIgnoreCase))
        {
            Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return;
        }

        await using MemoryStream request = new();
        await Request.Body.CopyToAsync(request, token);
        request.Position = 0;
        await RunUploadPackAsync(advertise: false, request, token);
    }

    private async Task RunUploadPackAsync(bool advertise, Stream request, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(options.MetadataGitDirectory)
            || !System.IO.File.Exists(Path.Combine(options.MetadataGitDirectory, "HEAD")))
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string metadataPath = Path.GetFullPath(options.MetadataGitDirectory);
        ProcessStartInfo start = new(options.GitExecutable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add($"safe.directory={metadataPath}");
        start.ArgumentList.Add("upload-pack");
        start.ArgumentList.Add("--stateless-rpc");
        if (advertise)
        {
            start.ArgumentList.Add("--advertise-refs");
        }

        start.ArgumentList.Add("--");
        start.ArgumentList.Add(metadataPath);

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("Git could not start.");
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        using CancellationTokenRegistration cancellation = timeout.Token.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process has already exited.
            }
        });
        Task<string> standardError = process.StandardError.ReadToEndAsync(timeout.Token);

        Response.Headers.CacheControl = "no-cache";
        Response.ContentType = advertise ? AdvertiseType : ResultType;
        if (advertise)
        {
            await Response.Body.WriteAsync("001e# service=git-upload-pack\n0000"u8.ToArray(), timeout.Token);
        }

        Task output = process.StandardOutput.BaseStream.CopyToAsync(Response.Body, timeout.Token);
        await request.CopyToAsync(process.StandardInput.BaseStream, timeout.Token);
        process.StandardInput.Close();
        await Task.WhenAll(output, process.WaitForExitAsync(timeout.Token), standardError);
        if (process.ExitCode == 0)
        {
            return;
        }

        logger.LogWarning("Metadata git upload-pack exited with code {ExitCode}.", process.ExitCode);
        if (Response.HasStarted)
        {
            HttpContext.Abort();
        }
        else
        {
            Response.StatusCode = StatusCodes.Status502BadGateway;
        }
    }
}
