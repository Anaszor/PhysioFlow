using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Domain.Exceptions;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.Storage;

public sealed class LocalObjectFileStorage : IFileStorage
{
    private const string ProviderName = "LocalObjectStore";
    private const string BucketName = "physioflow-private";

    private readonly PhysioDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTime;
    private readonly ILogger<LocalObjectFileStorage> _logger;
    private readonly string _storageRoot;

    public LocalObjectFileStorage(
        PhysioDbContext context,
        ICurrentUser currentUser,
        IDateTimeProvider dateTime,
        IHostEnvironment environment,
        ILogger<LocalObjectFileStorage> logger)
    {
        _context = context;
        _currentUser = currentUser;
        _dateTime = dateTime;
        _logger = logger;
        _storageRoot = Path.Combine(environment.ContentRootPath, "App_Data", "object-storage", BucketName);
    }

    public async Task<StoredFile> SaveValidatedImageAsync(
        FileUploadDescriptor file,
        string ownerUserId,
        string entityType,
        string entityId,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        if (file.Length <= 0 || file.Length > maxBytes)
        {
            throw new DomainException($"File size must be between 1 byte and {maxBytes / (1024 * 1024)} MB.", "file_size_invalid");
        }

        using var ms = new MemoryStream();
        await file.Content.CopyToAsync(ms, cancellationToken);
        var rawBytes = ms.ToArray();

        if (rawBytes.Length == 0 || rawBytes.Length > maxBytes)
        {
            throw new DomainException("File exceeds maximum allowed size.", "file_size_invalid");
        }

        return await SaveValidatedImageBytesAsync(
            rawBytes,
            SanitizeFileName(file.FileName),
            ownerUserId,
            entityType,
            entityId,
            cancellationToken);
    }

    public async Task<StoredFile> SaveValidatedDataUriPngAsync(
        string dataUri,
        string ownerUserId,
        string entityType,
        string entityId,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        const string prefix = "data:image/png;base64,";
        if (string.IsNullOrWhiteSpace(dataUri) || !dataUri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Signature must be a valid PNG image.", "invalid_image_format");
        }

        byte[] rawBytes;
        try
        {
            rawBytes = Convert.FromBase64String(dataUri[prefix.Length..]);
        }
        catch (FormatException)
        {
            throw new DomainException("Invalid base64 image payload.", "invalid_image_format");
        }

        if (rawBytes.Length == 0 || rawBytes.Length > maxBytes)
        {
            throw new DomainException("Signature image exceeds allowed size.", "file_size_invalid");
        }

        return await SaveValidatedImageBytesAsync(
            rawBytes,
            "patient-signature.png",
            ownerUserId,
            entityType,
            entityId,
            cancellationToken);
    }

    public async Task<FileStreamResult?> OpenAuthorizedReadAsync(Guid fileId, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.IsAuthenticated)
        {
            throw new ForbiddenAccessException();
        }

        var metadata = await _context.StoredFiles
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

        if (metadata is null || metadata.ScanStatus == FileScanStatus.Quarantined)
        {
            return null;
        }

        var isAllowed = metadata.EntityType switch
        {
            "UserAvatar" => metadata.OwnerUserId == _currentUser.UserId || _currentUser.IsAuthenticated,
            "PatientSignature" => _currentUser.HasPermission(Permissions.Appointments.Read)
                               || _currentUser.HasPermission(Permissions.Patients.Read),
            _ => metadata.OwnerUserId == _currentUser.UserId || _currentUser.HasPermission(Permissions.Users.Manage)
        };

        if (!isAllowed)
        {
            throw new ForbiddenAccessException();
        }

        var fullPath = ResolveSafePath(metadata.ObjectKey);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return new FileStreamResult(stream, metadata.ContentType, metadata.OriginalFileName);
    }

    public async Task SoftDeleteAsync(Guid fileId, CancellationToken cancellationToken = default)
    {
        var metadata = await _context.StoredFiles.FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);
        if (metadata is null)
        {
            return;
        }

        if (metadata.OwnerUserId != _currentUser.UserId && !_currentUser.HasPermission(Permissions.Users.Manage))
        {
            throw new ForbiddenAccessException();
        }

        _context.StoredFiles.Remove(metadata);
        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task<StoredFile> SaveValidatedImageBytesAsync(
        byte[] rawBytes,
        string sanitizedName,
        string ownerUserId,
        string entityType,
        string entityId,
        CancellationToken cancellationToken)
    {
        var (ext, contentType) = DetectMagicImageType(rawBytes);
        var cleanBytes = ext switch
        {
            ".jpg" => StripJpegMetadata(rawBytes),
            ".png" => StripPngMetadata(rawBytes),
            _ => rawBytes
        };

        var sha256 = Convert.ToHexString(SHA256.HashData(cleanBytes)).ToLowerInvariant();
        var nowUtc = _dateTime.UtcNow;
        var safeFolder = SanitizeSegment(entityType);
        var fileGuid = Guid.NewGuid().ToString("N");
        var objectKey = $"{safeFolder}/{nowUtc:yyyy}/{nowUtc:MM}/{fileGuid}{ext}";
        var fullPath = ResolveSafePath(objectKey);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, cleanBytes, cancellationToken);

        var storedFile = new StoredFile
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerUserId,
            EntityType = entityType,
            EntityId = entityId,
            StorageProvider = ProviderName,
            BucketName = BucketName,
            ObjectKey = objectKey,
            OriginalFileName = sanitizedName,
            ContentType = contentType,
            SizeBytes = cleanBytes.LongLength,
            Sha256Hash = sha256,
            Visibility = FileVisibility.Private,
            ScanStatus = FileScanStatus.Clean,
            CreatedAtUtc = nowUtc,
            CreatedBy = _currentUser.UserId ?? ownerUserId,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };

        try
        {
            _context.StoredFiles.Add(storedFile);
            await _context.SaveChangesAsync(cancellationToken);
            return storedFile;
        }
        catch (Exception ex)
        {
            // Orphan-safe cleanup if DB commit fails
            try
            {
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }
            }
            catch (IOException cleanupEx)
            {
                _logger.LogWarning(cleanupEx, "Failed to clean up orphaned object {ObjectKey}", objectKey);
            }

            _logger.LogError(ex, "Failed to persist StoredFile metadata for {ObjectKey}", objectKey);
            throw;
        }
    }

    private string ResolveSafePath(string objectKey)
    {
        var combined = Path.GetFullPath(Path.Combine(_storageRoot, objectKey.Replace('/', Path.DirectorySeparatorChar)));
        var rootFull = Path.GetFullPath(_storageRoot);
        if (!combined.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Invalid object storage path.", "invalid_storage_path");
        }
        return combined;
    }

    private static (string Extension, string ContentType) DetectMagicImageType(byte[] data)
    {
        if (data.Length >= 8
            && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47
            && data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A)
        {
            return (".png", "image/png");
        }

        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return (".jpg", "image/jpeg");
        }

        if (data.Length >= 12
            && data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46
            && data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
        {
            return (".webp", "image/webp");
        }

        throw new DomainException("Unsupported image signature. Allowed formats: JPEG, PNG, WebP.", "unsupported_file_type");
    }

    /// <summary>
    /// Removes JPEG APP1-APP15 (EXIF/XMP/IPTC) and COM comment segments while keeping image frames intact.
    /// </summary>
    private static byte[] StripJpegMetadata(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return data;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2); // SOI

        var index = 2;
        while (index + 1 < data.Length)
        {
            if (data[index] != 0xFF)
            {
                break;
            }

            while (index < data.Length && data[index] == 0xFF)
            {
                index++;
            }

            if (index >= data.Length)
            {
                break;
            }

            var marker = data[index++];
            if (marker == 0xDA) // SOS — write marker + all remaining entropy-coded scan data
            {
                output.WriteByte(0xFF);
                output.WriteByte(marker);
                output.Write(data, index, data.Length - index);
                return output.ToArray();
            }

            if (marker == 0xD9) // EOI
            {
                output.WriteByte(0xFF);
                output.WriteByte(marker);
                return output.ToArray();
            }

            if (index + 1 >= data.Length)
            {
                break;
            }

            var segmentLength = (data[index] << 8) | data[index + 1];
            if (segmentLength < 2 || index + segmentLength > data.Length)
            {
                return data;
            }

            var isMetadataSegment = (marker >= 0xE1 && marker <= 0xEF) || marker == 0xFE;
            if (!isMetadataSegment)
            {
                output.WriteByte(0xFF);
                output.WriteByte(marker);
                output.Write(data, index, segmentLength);
            }

            index += segmentLength;
        }

        return data;
    }

    /// <summary>
    /// Removes PNG text and EXIF metadata chunks (tEXt, iTXt, zTXt, eXIf) while keeping pixel chunks intact.
    /// </summary>
    private static byte[] StripPngMetadata(byte[] data)
    {
        if (data.Length < 8)
        {
            return data;
        }

        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 8); // PNG signature

        var index = 8;
        while (index + 12 <= data.Length)
        {
            var chunkLength = (data[index] << 24) | (data[index + 1] << 16) | (data[index + 2] << 8) | data[index + 3];
            if (chunkLength < 0 || index + 12 + chunkLength > data.Length)
            {
                return data;
            }

            var chunkType = System.Text.Encoding.ASCII.GetString(data, index + 4, 4);
            var totalChunkBytes = 12 + chunkLength;
            var isMetadataChunk = chunkType is "tEXt" or "iTXt" or "zTXt" or "eXIf";

            if (!isMetadataChunk)
            {
                output.Write(data, index, totalChunkBytes);
            }

            index += totalChunkBytes;
            if (chunkType == "IEND")
            {
                break;
            }
        }

        return output.ToArray();
    }

    private static string SanitizeFileName(string name)
    {
        var baseName = Path.GetFileName(name ?? "upload");
        var safeChars = baseName.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_').ToArray();
        return safeChars.Length > 0 ? new string(safeChars) : "upload.bin";
    }

    private static string SanitizeSegment(string segment)
    {
        var safeChars = (segment ?? "files").Where(char.IsLetterOrDigit).ToArray();
        return safeChars.Length > 0 ? new string(safeChars).ToLowerInvariant() : "files";
    }
}
