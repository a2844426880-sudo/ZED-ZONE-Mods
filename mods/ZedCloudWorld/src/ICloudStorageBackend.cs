using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZedCloudWorld
{
    public interface ICloudStorageBackend
    {
        string DescribeTarget();
        Task<(bool ok, string message)> TestConnectionAsync(CancellationToken ct);
        Task EnsureWorldLayoutAsync(CancellationToken ct);
        Task<string> ReadTextAsync(string relativePath, CancellationToken ct);
        Task WriteTextAsync(string relativePath, string content, CancellationToken ct);
        Task<byte[]> ReadBytesAsync(string relativePath, CancellationToken ct);
        Task WriteBytesAsync(string relativePath, byte[] data, CancellationToken ct);
        Task<List<string>> ListFilesAsync(string relativeDir, CancellationToken ct);
        Task DeleteAsync(string relativePath, CancellationToken ct);
    }

    public static class CloudStorageFactory
    {
        public static ICloudStorageBackend Create(CloudWorldEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            switch (entry.BackendType)
            {
                case CloudBackendType.Folder:
                    return new FolderStorageBackend(entry);
                case CloudBackendType.WebDav:
                    return new WebDavStorageBackend(entry);
                default:
                    throw new NotSupportedException("Unsupported backend type: " + entry.BackendType);
            }
        }
    }
}
