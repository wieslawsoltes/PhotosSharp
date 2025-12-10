using System.Text.Json.Serialization;

namespace PhotosSharp.Core.Photos;

public enum AssetType
{
    Unknown = 0,
    Image,
    Video,
    LivePhoto
}

public sealed record Album(
    string Id,
    string Name,
    int? AssetCount,
    string? Type,
    string? CoverAssetId,
    DateTimeOffset? Created,
    DateTimeOffset? Modified);

public sealed record Asset(
    string Id,
    AssetType Type,
    string? Filename,
    DateTimeOffset? Created,
    DateTimeOffset? Modified,
    int? Width,
    int? Height,
    IReadOnlyList<MediaResource> Resources,
    IReadOnlyList<string>? AlbumIds = null);

public sealed record MediaResource(
    string Id,
    string ResourceType,
    Uri Url,
    long? Size,
    int? Width,
    int? Height,
    string? Checksum = null,
    string? ChecksumAlgorithm = null);

public sealed record PagingOptions(int? Limit = null, string? Cursor = null, string? SyncToken = null);

public sealed record SyncPage<T>(IReadOnlyList<T> Items, string? NextCursor, string? SyncToken);

internal sealed record AlbumResponse(
    [property: JsonPropertyName("albums")] List<AlbumDto>? Albums,
    [property: JsonPropertyName("nextCursor")] string? NextCursor,
    [property: JsonPropertyName("syncToken")] string? SyncToken);

internal sealed record AlbumDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("assetCount")] int? AssetCount,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("coverAssetId")] string? CoverAssetId,
    [property: JsonPropertyName("created")] DateTimeOffset? Created,
    [property: JsonPropertyName("modified")] DateTimeOffset? Modified);

internal sealed record AssetResponse(
    [property: JsonPropertyName("assets")] List<AssetDto>? Assets,
    [property: JsonPropertyName("nextCursor")] string? NextCursor,
    [property: JsonPropertyName("syncToken")] string? SyncToken);

internal sealed record AssetDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("mediaType")] string MediaType,
    [property: JsonPropertyName("filename")] string? Filename,
    [property: JsonPropertyName("created")] DateTimeOffset? Created,
    [property: JsonPropertyName("modified")] DateTimeOffset? Modified,
    [property: JsonPropertyName("width")] int? Width,
    [property: JsonPropertyName("height")] int? Height,
    [property: JsonPropertyName("albumIds")] List<string>? AlbumIds,
    [property: JsonPropertyName("resources")] List<MediaResourceDto>? Resources);

internal sealed record MediaResourceDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string ResourceType,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("size")] long? Size,
    [property: JsonPropertyName("width")] int? Width,
    [property: JsonPropertyName("height")] int? Height,
    [property: JsonPropertyName("checksum")] string? Checksum,
    [property: JsonPropertyName("checksumAlgorithm")] string? ChecksumAlgorithm);
