// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Extended.API.Option;

namespace Snap.Hutao.Extended.API.Service.Yae;

public sealed class YaeMetadataService
{
    private const int MaxMetadataSize = 8 * 1024 * 1024;

    private static readonly string[] MetadataUrls =
    [
        "https://rin.holohat.work/schicksal/metadata",
        "https://ena-rin.holohat.work/schicksal/metadata",
        "https://cn-cd-1259389942.file.myqcloud.com/schicksal/metadata",
    ];

    private static readonly JsonSerializerOptions JsonOptions = new();

    private readonly HttpClient httpClient;
    private readonly ILogger<YaeMetadataService> logger;
    private readonly string? snapshotPath;
    private readonly IReadOnlyDictionary<string, YaeRegionPair> regions;

    public YaeMetadataService(HttpClient httpClient, AppOptions options, ILogger<YaeMetadataService> logger)
    {
        this.httpClient = httpClient;
        this.logger = logger;
        snapshotPath = options.YaeMetadataPath;
        regions = options.YaeRegions;
    }

    internal async Task<string?> GetAchievementFieldIdJsonAsync(string version, CancellationToken token)
    {
        bool foundOtherVersion = false;
        using CancellationTokenSource online = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (!string.IsNullOrWhiteSpace(snapshotPath))
        {
            // Reserve time for a local fallback even when the first mirror hangs.
            online.CancelAfter(TimeSpan.FromSeconds(4));
        }

        foreach (string url in MetadataUrls)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(online.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                using HttpResponseMessage response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                await response.Content.LoadIntoBufferAsync(MaxMetadataSize, timeout.Token).ConfigureAwait(false);
                byte[] data = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
                if (GetMatchingJson(data, version) is { } json)
                {
                    return json;
                }

                foundOtherVersion = true;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException)
            {
                token.ThrowIfCancellationRequested();
                logger.LogWarning("Metadata mirror {Host} failed with {Error} (HTTP {Status}).", new Uri(url).Host, ex.GetType().Name, (int?)(ex as HttpRequestException)?.StatusCode);
                if (online.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        token.ThrowIfCancellationRequested();
        if (!string.IsNullOrWhiteSpace(snapshotPath))
        {
            try
            {
                // Read one operator-configured file. Neither the version nor the request path selects a disk path.
                byte[] data = await ReadSnapshotAsync(snapshotPath, token).ConfigureAwait(false);
                if (GetMatchingJson(data, version) is { } json)
                {
                    logger.LogInformation("Using local Yae metadata snapshot for game version {Version}.", version);
                    return json;
                }

                foundOtherVersion = true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                logger.LogWarning("Yae metadata snapshot unavailable ({Error}).", ex.GetType().Name);
            }
        }

        if (foundOtherVersion)
        {
            return null;
        }

        throw new HttpRequestException("No usable Yae metadata mirror responded.");
    }

    private static async Task<byte[]> ReadSnapshotAsync(string fileName, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(fileName) || Path.GetFullPath(fileName).Split(Path.DirectorySeparatorChar).Contains("wwwroot", StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Expected an absolute snapshot path outside wwwroot.");
        }

        await using FileStream input = new(fileName, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = input.Length;
        if (length is <= 0 or > MaxMetadataSize)
        {
            throw new InvalidDataException("Invalid metadata snapshot size.");
        }

        byte[] bytes = new byte[(int)length];
        await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    private string? GetMatchingJson(byte[] data, string version)
    {
        YaeMetadata metadata = DecodeAchievementInfo(data);
        if (!Version.TryParse(metadata.Version, out _))
        {
            throw new InvalidDataException("Invalid metadata version.");
        }

        if (!string.Equals(version, metadata.Version, StringComparison.Ordinal) ||
            !regions.TryGetValue(version, out YaeRegionPair? pair))
        {
            return null;
        }

        // Neither the wire order nor the numeric order carries regional semantics.
        if (pair.Chinese == pair.Oversea || pair.Chinese == 0 || pair.Oversea == 0 ||
            !metadata.MethodRva.TryGetValue(pair.Chinese, out MethodRvaConfig? chinese) ||
            !metadata.MethodRva.TryGetValue(pair.Oversea, out MethodRvaConfig? oversea))
        {
            throw new InvalidDataException("The client build identifiers do not match the verified region pair.");
        }

        AchievementFieldId fieldId = new()
        {
            Id = (int)metadata.Id,
            Status = (int)metadata.Status,
            TotalProgress = (int)metadata.TotalProgress,
            CurrentProgress = (int)metadata.CurrentProgress,
            FinishTimestamp = (int)metadata.FinishTimestamp,
            NativeConfig = new NativeConfiguration
            {
                StoreCmdId = metadata.StoreCmdId,
                AchievementCmdId = metadata.AchievementCmdId,
                MethodRva = new MethodRvaWrapper
                {
                    Chinese = ToMethodRva(chinese),
                    Oversea = ToMethodRva(oversea),
                },
            },
        };

        if (!fieldId.IsValid())
        {
            throw new InvalidDataException("Incomplete achievement metadata.");
        }

        return JsonSerializer.Serialize(fieldId, JsonOptions);
    }

    private static MethodRva ToMethodRva(MethodRvaConfig config)
    {
        return new MethodRva
        {
            DoCmd = config.DoCmd,
            UpdateNormalProp = config.UpdateNormalProp,
            NewString = config.NewString,
            FindGameObject = config.FindGameObject,
            EventSystemUpdate = config.EventSystemUpdate,
            SimulatePointerClick = config.SimulatePointerClick,
            ToInt32 = config.ToInt32,
            TcpStatePtr = config.TcpStatePtr,
            SharedInfoPtr = config.SharedInfoPtr,
            Decompress = config.Decompress,
        };
    }

    private static YaeMetadata DecodeAchievementInfo(ReadOnlySpan<byte> data)
    {
        YaeMetadata metadata = new()
        {
            Version = string.Empty,
        };

        int offset = 0;
        while (offset < data.Length)
        {
            (int fieldNumber, int wireType) = ReadTag(data, ref offset);
            if (fieldNumber == 1 && wireType == 2)
            {
                metadata.Version = Encoding.UTF8.GetString(ReadLengthDelimited(data, ref offset));
            }
            else if (fieldNumber == 4 && wireType == 2)
            {
                DecodePbInfo(ReadLengthDelimited(data, ref offset), metadata);
            }
            else if (fieldNumber == 5 && wireType == 2)
            {
                DecodeNativeConfig(ReadLengthDelimited(data, ref offset), metadata);
            }
            else
            {
                SkipValue(data, ref offset, wireType);
            }
        }

        return metadata;
    }

    private static void DecodePbInfo(ReadOnlySpan<byte> data, YaeMetadata metadata)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            (int fieldNumber, int wireType) = ReadTag(data, ref offset);
            if (wireType == 0)
            {
                uint value = (uint)ReadVarint(data, ref offset);
                switch (fieldNumber)
                {
                    case 1: metadata.Id = value; break;
                    case 2: metadata.Status = value; break;
                    case 3: metadata.TotalProgress = value; break;
                    case 4: metadata.CurrentProgress = value; break;
                    case 5: metadata.FinishTimestamp = value; break;
                }
            }
            else
            {
                SkipValue(data, ref offset, wireType);
            }
        }
    }

    private static void DecodeNativeConfig(ReadOnlySpan<byte> data, YaeMetadata metadata)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            (int fieldNumber, int wireType) = ReadTag(data, ref offset);
            if (wireType == 0)
            {
                uint value = (uint)ReadVarint(data, ref offset);
                switch (fieldNumber)
                {
                    case 1: metadata.StoreCmdId = value; break;
                    case 2: metadata.AchievementCmdId = value; break;
                }
            }
            else if (fieldNumber == 10 && wireType == 2)
            {
                (uint key, MethodRvaConfig config) = DecodeMethodRvaMapEntry(ReadLengthDelimited(data, ref offset));
                if (!metadata.MethodRva.TryAdd(key, config))
                {
                    throw new InvalidDataException("Duplicate client build identifier.");
                }
            }
            else
            {
                SkipValue(data, ref offset, wireType);
            }
        }
    }

    private static (uint Key, MethodRvaConfig Value) DecodeMethodRvaMapEntry(ReadOnlySpan<byte> data)
    {
        uint key = 0;
        MethodRvaConfig config = new();
        int offset = 0;
        while (offset < data.Length)
        {
            (int fieldNumber, int wireType) = ReadTag(data, ref offset);
            if (fieldNumber == 1 && wireType == 0)
            {
                key = (uint)ReadVarint(data, ref offset);
            }
            else if (fieldNumber == 2 && wireType == 2)
            {
                config = DecodeMethodRvaConfig(ReadLengthDelimited(data, ref offset));
            }
            else
            {
                SkipValue(data, ref offset, wireType);
            }
        }

        return (key, config);
    }

    private static MethodRvaConfig DecodeMethodRvaConfig(ReadOnlySpan<byte> data)
    {
        MethodRvaConfig config = new();
        int offset = 0;
        while (offset < data.Length)
        {
            (int fieldNumber, int wireType) = ReadTag(data, ref offset);
            if (wireType == 0)
            {
                uint value = (uint)ReadVarint(data, ref offset);
                switch (fieldNumber)
                {
                    case 1: config.DoCmd = value; break;
                    case 3: config.UpdateNormalProp = value; break;
                    case 4: config.NewString = value; break;
                    case 5: config.FindGameObject = value; break;
                    case 6: config.EventSystemUpdate = value; break;
                    case 7: config.SimulatePointerClick = value; break;
                    case 8: config.ToInt32 = value; break;
                    case 9: config.TcpStatePtr = value; break;
                    case 10: config.SharedInfoPtr = value; break;
                    case 11: config.Decompress = value; break;
                }
            }
            else
            {
                SkipValue(data, ref offset, wireType);
            }
        }

        return config;
    }

    private static (int FieldNumber, int WireType) ReadTag(ReadOnlySpan<byte> data, ref int offset)
    {
        ulong tag = ReadVarint(data, ref offset);
        return ((int)(tag >> 3), (int)(tag & 7));
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> data, ref int offset)
    {
        ulong result = 0;
        int shift = 0;
        while (true)
        {
            if (offset >= data.Length || shift > 63 || (shift == 63 && data[offset] > 1))
            {
                throw new InvalidDataException("Truncated or invalid metadata integer.");
            }

            byte value = data[offset++];
            result |= (ulong)(value & 0x7F) << shift;
            if ((value & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
        }
    }

    private static ReadOnlySpan<byte> ReadLengthDelimited(ReadOnlySpan<byte> data, ref int offset)
    {
        ulong size = ReadVarint(data, ref offset);
        if (size > (ulong)(data.Length - offset))
        {
            throw new InvalidDataException("Truncated metadata field.");
        }

        int length = (int)size;
        ReadOnlySpan<byte> result = data.Slice(offset, length);
        offset += length;
        return result;
    }

    private static void SkipValue(ReadOnlySpan<byte> data, ref int offset, int wireType)
    {
        switch (wireType)
        {
            case 0:
                ReadVarint(data, ref offset);
                break;
            case 1:
                offset += 8;
                break;
            case 2:
                ReadLengthDelimited(data, ref offset);
                break;
            case 5:
                offset += 4;
                break;
            default:
                throw new InvalidDataException($"Unsupported protobuf wire type: {wireType}");
        }

        if (offset > data.Length)
        {
            throw new InvalidDataException("Truncated metadata value.");
        }
    }
}
