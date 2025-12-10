using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PhotosSharp.Core.Photos;

namespace PhotosSharp.Core.Storage;

public sealed class SqliteMetadataStore : IMetadataStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly string _databasePath;
    private bool _initialized;

    public SqliteMetadataStore(string databasePath)
    {
        _databasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var command = connection.CreateCommand();
        command.CommandText = @"
        PRAGMA journal_mode=WAL;

        CREATE TABLE IF NOT EXISTS albums(
            accountId TEXT NOT NULL,
            id TEXT NOT NULL,
            name TEXT NOT NULL,
            assetCount INTEGER,
            type TEXT,
            coverAssetId TEXT,
            created TEXT,
            modified TEXT,
            PRIMARY KEY (accountId, id)
        );

        CREATE TABLE IF NOT EXISTS assets(
            accountId TEXT NOT NULL,
            id TEXT NOT NULL,
            type INTEGER,
            filename TEXT,
            created TEXT,
            modified TEXT,
            width INTEGER,
            height INTEGER,
            PRIMARY KEY (accountId, id)
        );

        CREATE TABLE IF NOT EXISTS asset_resources(
            accountId TEXT NOT NULL,
            assetId TEXT NOT NULL,
            resourceId TEXT NOT NULL,
            resourceType TEXT,
            url TEXT,
            size INTEGER,
            width INTEGER,
            height INTEGER,
            checksum TEXT,
            checksumAlgorithm TEXT,
            PRIMARY KEY (accountId, assetId, resourceId)
        );

        CREATE TABLE IF NOT EXISTS asset_album(
            accountId TEXT NOT NULL,
            assetId TEXT NOT NULL,
            albumId TEXT NOT NULL,
            PRIMARY KEY (accountId, assetId, albumId)
        );

        CREATE TABLE IF NOT EXISTS sync_state(
            accountId TEXT PRIMARY KEY,
            albumsSyncToken TEXT,
            assetsSyncToken TEXT,
            updatedAtUtc TEXT
        );

        CREATE INDEX IF NOT EXISTS idx_assets_account ON assets(accountId);
        CREATE INDEX IF NOT EXISTS idx_albums_account ON albums(accountId);
        ";

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        _initialized = true;
    }

    public async Task SaveAlbumsAsync(string accountId, IEnumerable<Album> albums, string? syncToken, CancellationToken cancellationToken)
    {
        await EnsureInitialized(cancellationToken).ConfigureAwait(false);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var album in albums)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = @"
            INSERT INTO albums (accountId, id, name, assetCount, type, coverAssetId, created, modified)
            VALUES ($accountId, $id, $name, $assetCount, $type, $coverAssetId, $created, $modified)
            ON CONFLICT(accountId, id) DO UPDATE SET
                name=excluded.name,
                assetCount=excluded.assetCount,
                type=excluded.type,
                coverAssetId=excluded.coverAssetId,
                created=excluded.created,
                modified=excluded.modified;";

            command.Parameters.AddWithValue("$accountId", accountId);
            command.Parameters.AddWithValue("$id", album.Id);
            command.Parameters.AddWithValue("$name", album.Name);
            command.Parameters.AddWithValue("$assetCount", (object?)album.AssetCount ?? DBNull.Value);
            command.Parameters.AddWithValue("$type", (object?)album.Type ?? DBNull.Value);
            command.Parameters.AddWithValue("$coverAssetId", (object?)album.CoverAssetId ?? DBNull.Value);
            command.Parameters.AddWithValue("$created", album.Created?.UtcDateTime.ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
            command.Parameters.AddWithValue("$modified", album.Modified?.UtcDateTime.ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        if (syncToken is not null)
        {
            await UpsertSyncState(connection, transaction, accountId, syncToken, assetsSyncToken: null, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAssetsAsync(string accountId, IEnumerable<Asset> assets, string? syncToken, CancellationToken cancellationToken)
    {
        await EnsureInitialized(cancellationToken).ConfigureAwait(false);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        foreach (var asset in assets)
        {
            await UpsertAsset(connection, transaction, accountId, asset, cancellationToken).ConfigureAwait(false);
        }

        if (syncToken is not null)
        {
            await UpsertSyncState(connection, transaction, accountId, albumsSyncToken: null, assetsSyncToken: syncToken, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Album>> GetAlbumsAsync(string accountId, CancellationToken cancellationToken)
    {
        await EnsureInitialized(cancellationToken).ConfigureAwait(false);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, assetCount, type, coverAssetId, created, modified FROM albums WHERE accountId=$accountId;";
        command.Parameters.AddWithValue("$accountId", accountId);

        var results = new List<Album>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(new Album(
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)));
        }

        return results;
    }

    public async Task<IReadOnlyList<Asset>> GetAssetsAsync(string accountId, CancellationToken cancellationToken)
    {
        await EnsureInitialized(cancellationToken).ConfigureAwait(false);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var assets = new Dictionary<string, AssetBuilder>(StringComparer.OrdinalIgnoreCase);

        var assetCmd = connection.CreateCommand();
        assetCmd.CommandText = "SELECT id, type, filename, created, modified, width, height FROM assets WHERE accountId=$accountId;";
        assetCmd.Parameters.AddWithValue("$accountId", accountId);

        await using (var reader = await assetCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var id = reader.GetString(0);
                assets[id] = new AssetBuilder
                {
                    Id = id,
                    Type = (AssetType)(reader.IsDBNull(1) ? 0 : reader.GetInt32(1)),
                    Filename = reader.IsDBNull(2) ? null : reader.GetString(2),
                    Created = reader.IsDBNull(3) ? null : DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                    Modified = reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                    Width = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    Height = reader.IsDBNull(6) ? null : reader.GetInt32(6)
                };
            }
        }

        var resourceCmd = connection.CreateCommand();
        resourceCmd.CommandText = "SELECT assetId, resourceId, resourceType, url, size, width, height, checksum, checksumAlgorithm FROM asset_resources WHERE accountId=$accountId;";
        resourceCmd.Parameters.AddWithValue("$accountId", accountId);

        await using (var reader = await resourceCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var assetId = reader.GetString(0);
                if (!assets.TryGetValue(assetId, out var builder))
                {
                    continue;
                }

                var uri = Uri.TryCreate(reader.IsDBNull(3) ? string.Empty : reader.GetString(3), UriKind.Absolute, out var parsed)
                    ? parsed
                    : new Uri("about:blank");

                builder.Resources.Add(new MediaResource(
                    reader.GetString(1),
                    reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                    uri,
                    reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    reader.IsDBNull(6) ? null : reader.GetInt32(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8)));
            }
        }

        var albumMapCmd = connection.CreateCommand();
        albumMapCmd.CommandText = "SELECT assetId, albumId FROM asset_album WHERE accountId=$accountId;";
        albumMapCmd.Parameters.AddWithValue("$accountId", accountId);

        await using (var reader = await albumMapCmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var assetId = reader.GetString(0);
                if (!assets.TryGetValue(assetId, out var builder))
                {
                    continue;
                }

                builder.AlbumIds.Add(reader.GetString(1));
            }
        }

        return assets.Values.Select(b => b.Build()).ToArray();
    }

    public async Task<SyncState?> GetSyncStateAsync(string accountId, CancellationToken cancellationToken)
    {
        await EnsureInitialized(cancellationToken).ConfigureAwait(false);

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        var command = connection.CreateCommand();
        command.CommandText = "SELECT albumsSyncToken, assetsSyncToken, updatedAtUtc FROM sync_state WHERE accountId=$accountId;";
        command.Parameters.AddWithValue("$accountId", accountId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var updated = reader.IsDBNull(2)
            ? DateTimeOffset.UtcNow
            : DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

        return new SyncState(accountId,
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            updated);
    }

    private async Task UpsertAsset(SqliteConnection connection, SqliteTransaction transaction, string accountId, Asset asset, CancellationToken cancellationToken)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = @"
        INSERT INTO assets (accountId, id, type, filename, created, modified, width, height)
        VALUES ($accountId, $id, $type, $filename, $created, $modified, $width, $height)
        ON CONFLICT(accountId, id) DO UPDATE SET
            type=excluded.type,
            filename=excluded.filename,
            created=excluded.created,
            modified=excluded.modified,
            width=excluded.width,
            height=excluded.height;";

        cmd.Parameters.AddWithValue("$accountId", accountId);
        cmd.Parameters.AddWithValue("$id", asset.Id);
        cmd.Parameters.AddWithValue("$type", (int)asset.Type);
        cmd.Parameters.AddWithValue("$filename", (object?)asset.Filename ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created", asset.Created?.UtcDateTime.ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$modified", asset.Modified?.UtcDateTime.ToString("o", CultureInfo.InvariantCulture) ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$width", (object?)asset.Width ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$height", (object?)asset.Height ?? DBNull.Value);

        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        var deleteResources = connection.CreateCommand();
        deleteResources.Transaction = transaction;
        deleteResources.CommandText = "DELETE FROM asset_resources WHERE accountId=$accountId AND assetId=$assetId;";
        deleteResources.Parameters.AddWithValue("$accountId", accountId);
        deleteResources.Parameters.AddWithValue("$assetId", asset.Id);
        await deleteResources.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        if (asset.Resources.Count > 0)
        {
            foreach (var resource in asset.Resources)
            {
                var resCmd = connection.CreateCommand();
                resCmd.Transaction = transaction;
                resCmd.CommandText = @"
                INSERT OR REPLACE INTO asset_resources (accountId, assetId, resourceId, resourceType, url, size, width, height, checksum, checksumAlgorithm)
                VALUES ($accountId, $assetId, $resourceId, $resourceType, $url, $size, $width, $height, $checksum, $checksumAlgorithm);";

                resCmd.Parameters.AddWithValue("$accountId", accountId);
                resCmd.Parameters.AddWithValue("$assetId", asset.Id);
                resCmd.Parameters.AddWithValue("$resourceId", resource.Id);
                resCmd.Parameters.AddWithValue("$resourceType", resource.ResourceType);
                resCmd.Parameters.AddWithValue("$url", resource.Url.ToString());
                resCmd.Parameters.AddWithValue("$size", (object?)resource.Size ?? DBNull.Value);
                resCmd.Parameters.AddWithValue("$width", (object?)resource.Width ?? DBNull.Value);
                resCmd.Parameters.AddWithValue("$height", (object?)resource.Height ?? DBNull.Value);
                resCmd.Parameters.AddWithValue("$checksum", (object?)resource.Checksum ?? DBNull.Value);
                resCmd.Parameters.AddWithValue("$checksumAlgorithm", (object?)resource.ChecksumAlgorithm ?? DBNull.Value);

                await resCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        var deleteAlbumMap = connection.CreateCommand();
        deleteAlbumMap.Transaction = transaction;
        deleteAlbumMap.CommandText = "DELETE FROM asset_album WHERE accountId=$accountId AND assetId=$assetId;";
        deleteAlbumMap.Parameters.AddWithValue("$accountId", accountId);
        deleteAlbumMap.Parameters.AddWithValue("$assetId", asset.Id);
        await deleteAlbumMap.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        if (asset.AlbumIds is not null)
        {
            foreach (var albumId in asset.AlbumIds)
            {
                var mapCmd = connection.CreateCommand();
                mapCmd.Transaction = transaction;
                mapCmd.CommandText = "INSERT OR IGNORE INTO asset_album (accountId, assetId, albumId) VALUES ($accountId, $assetId, $albumId);";
                mapCmd.Parameters.AddWithValue("$accountId", accountId);
                mapCmd.Parameters.AddWithValue("$assetId", asset.Id);
                mapCmd.Parameters.AddWithValue("$albumId", albumId);
                await mapCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task UpsertSyncState(SqliteConnection connection, SqliteTransaction transaction, string accountId, string? albumsSyncToken, string? assetsSyncToken, CancellationToken cancellationToken)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = @"
        INSERT INTO sync_state (accountId, albumsSyncToken, assetsSyncToken, updatedAtUtc)
        VALUES ($accountId, $albumsSyncToken, $assetsSyncToken, $updatedAtUtc)
        ON CONFLICT(accountId) DO UPDATE SET
            albumsSyncToken=COALESCE(excluded.albumsSyncToken, sync_state.albumsSyncToken),
            assetsSyncToken=COALESCE(excluded.assetsSyncToken, sync_state.assetsSyncToken),
            updatedAtUtc=excluded.updatedAtUtc;";

        cmd.Parameters.AddWithValue("$accountId", accountId);
        cmd.Parameters.AddWithValue("$albumsSyncToken", (object?)albumsSyncToken ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$assetsSyncToken", (object?)assetsSyncToken ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$updatedAtUtc", DateTimeOffset.UtcNow.UtcDateTime.ToString("o", CultureInfo.InvariantCulture));

        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureInitialized(CancellationToken cancellationToken)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private SqliteConnection CreateConnection()
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        };

        return new SqliteConnection(builder.ConnectionString);
    }

    private sealed class AssetBuilder
    {
        public string Id { get; set; } = string.Empty;
        public AssetType Type { get; set; }
        public string? Filename { get; set; }
        public DateTimeOffset? Created { get; set; }
        public DateTimeOffset? Modified { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }
        public List<MediaResource> Resources { get; } = new();
        public List<string> AlbumIds { get; } = new();

        public Asset Build() => new(Id, Type, Filename, Created, Modified, Width, Height, Resources, AlbumIds);
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
