// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Extended.API.Model.Legacy;

namespace Snap.Hutao.Extended.API.Model.RoleCombat;

public sealed class RoleCombatStatisticsItem
{
    public int ScheduleId { get; set; }

    public int RecordTotal { get; set; }

    public long Timestamp { get; set; }

    public List<ItemRate<uint, double>> BackupAvatarRates { get; set; } = default!;
}