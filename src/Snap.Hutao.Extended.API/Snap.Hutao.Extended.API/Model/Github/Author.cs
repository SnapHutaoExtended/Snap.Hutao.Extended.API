// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Extended.API.Model.Github;

public sealed class Author
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = default!;
}