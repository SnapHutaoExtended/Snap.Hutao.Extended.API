// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.Extended.API.Service.Yae;

public sealed class AchievementFieldId
{
    [JsonPropertyName("id")]
    public required int Id { get; init; }

    [JsonPropertyName("status")]
    public required int Status { get; init; }

    [JsonPropertyName("totalProgress")]
    public required int TotalProgress { get; init; }

    [JsonPropertyName("currentProgress")]
    public required int CurrentProgress { get; init; }

    [JsonPropertyName("finishTimestamp")]
    public required int FinishTimestamp { get; init; }

    [JsonPropertyName("nativeConfig")]
    public required NativeConfiguration NativeConfig { get; init; }

    internal bool IsValid()
    {
        int[] fields = [Id, Status, CurrentProgress, TotalProgress, FinishTimestamp];
        return fields.All(field => field > 0)
            && fields.Distinct().Count() == fields.Length
            && NativeConfig is { StoreCmdId: > 0, AchievementCmdId: > 0, MethodRva: { Chinese: { } chinese, Oversea: { } oversea } }
            && !chinese.IsEmpty() && !oversea.IsEmpty();
    }
}
