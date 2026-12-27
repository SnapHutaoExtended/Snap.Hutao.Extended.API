// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Extended.API.Service.Yae;

public sealed class NativeConfiguration
{
    [JsonPropertyName("storeCmdId")]
    public required uint StoreCmdId { get; init; }

    [JsonPropertyName("achievementCmdId")]
    public required uint AchievementCmdId { get; init; }

    // Pre-published files can supply this capability. The upstream metadata
    // currently has no such field, so generated files must omit it.
    [JsonPropertyName("avatarCmdId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? AvatarCmdId { get; init; }

    [JsonPropertyName("methodRva")]
    public required MethodRvaWrapper MethodRva { get; init; }
}
