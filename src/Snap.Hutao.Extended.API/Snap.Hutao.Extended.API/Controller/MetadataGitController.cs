// Copyright (c) FurinaChronicle. All rights reserved.
// Licensed under the MIT license.

using Microsoft.AspNetCore.RateLimiting;

namespace Snap.Hutao.Extended.API.Controller;

// Fallback for deployments without an edge route. Never serve repository objects from the API.
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting("metadata-git")]
[Route("_assets/git/Snap.Metadata.git")]
public sealed class MetadataGitController : ControllerBase
{
    internal const string Repository = "https://github.com/SnapHutaoExtended/Snap.Metadata";
    internal const string CloneUrl = Repository + ".git";

    [HttpGet("info/refs")]
    public IActionResult Advertise([FromQuery] string? service)
    {
        return service is "git-upload-pack"
            ? RedirectPreserveMethod(CloneUrl + "/info/refs?service=git-upload-pack")
            : NotFound();
    }

    [HttpPost("git-upload-pack")]
    [RequestSizeLimit(1024 * 1024)]
    [Consumes("application/x-git-upload-pack-request")]
    public IActionResult Fetch()
    {
        return RedirectPreserveMethod(CloneUrl + "/git-upload-pack");
    }
}
