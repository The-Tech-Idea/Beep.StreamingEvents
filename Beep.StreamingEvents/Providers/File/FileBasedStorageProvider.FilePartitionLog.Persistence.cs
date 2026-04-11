using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        private sealed partial class FilePartitionLog
        {
            private const int SegmentLogBufferSize = 64 * 1024;
            private const int SegmentIndexBufferSize = 16 * 1024;

            private void OpenNewSegment(long baseOffset)
            {
                var logPath = Path.Combine(_partDir, $"segment-{baseOffset}.log");
                var idxPath = Path.Combine(_partDir, $"segment-{baseOffset}.idx");
                var logExisted = File.Exists(logPath);
                var idxExisted = File.Exists(idxPath);
                FileStream? newLog = null;
                FileStream? newIdx = null;

                try
                {
                    newLog = OpenSegmentLogWriter(logPath, FileMode.OpenOrCreate);
                    newLog.Seek(0, SeekOrigin.End);
                    newIdx = OpenSegmentIndexWriter(idxPath, FileMode.OpenOrCreate);
                    newIdx.Seek(0, SeekOrigin.End);

                    _activeBaseOffset = baseOffset;
                    _activeLog = newLog;
                    _activeIdx = newIdx;
                    newLog = null;
                    newIdx = null;
                    _bytesSinceLastIndex = 0;

                    _segments[baseOffset] = new SegmentInfo
                    {
                        BaseOffset = baseOffset,
                        LogPath = logPath,
                        IdxPath = idxPath
                    };
                }
                catch (Exception ex)
                {
                    newIdx?.Dispose();
                    newLog?.Dispose();

                    if (!logExisted && File.Exists(logPath))
                        TryDeleteFile(logPath, "segment log");
                    if (!idxExisted && File.Exists(idxPath))
                        TryDeleteFile(idxPath, "segment index");

                    _logger?.LogError(ex,
                        "File storage provider write failed to open segment base offset {BaseOffset} at {LogPath} and {IndexPath} for topic {Topic} partition {Partition}",
                        baseOffset,
                        logPath,
                        idxPath,
                        _topicName,
                        _partition);
                    throw;
                }
            }

            private void RollSegment()
            {
                CloseActiveSegment("segment roll");
                OpenNewSegment(_nextOffset);
            }

            private void CloseActiveSegment(string operation)
            {
                var activeLog = _activeLog;
                var activeIdx = _activeIdx;
                _activeLog = null;
                _activeIdx = null;

                Exception? flushError = null;

                try
                {
                    activeLog?.Flush();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    flushError = ex;
                }
                finally
                {
                    activeLog?.Dispose();
                }

                try
                {
                    activeIdx?.Flush();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    flushError ??= ex;
                }
                finally
                {
                    activeIdx?.Dispose();
                }

                if (flushError != null)
                {
                    _logger?.LogWarning(flushError,
                        "File storage provider write failed to close active segment during {Operation} for topic {Topic} partition {Partition}",
                        operation,
                        _topicName,
                        _partition);
                    throw flushError;
                }
            }

            private void FlushActiveLog(string operation)
            {
                try
                {
                    _activeLog?.Flush();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider write failed to flush active segment log during {Operation} for topic {Topic} partition {Partition}",
                        operation,
                        _topicName,
                        _partition);
                    throw;
                }
            }

            private void PrepareSegmentOpenTarget(long baseOffset, string operation)
            {
                TryDeleteBlockingSegmentDirectory(Path.Combine(_partDir, $"segment-{baseOffset}.log"), "segment log", operation);
                TryDeleteBlockingSegmentDirectory(Path.Combine(_partDir, $"segment-{baseOffset}.idx"), "segment index", operation);
                _suppressedSparseIndexes.Remove(Path.Combine(_partDir, $"segment-{baseOffset}.idx"));
            }

            private void TryDeleteBlockingSegmentDirectory(string path, string pathKind, string operation)
            {
                if (!Directory.Exists(path))
                    return;

                try
                {
                    Directory.Delete(path, recursive: true);
                    _suppressedSparseIndexes.Remove(path);
                    _logger?.LogWarning(
                        "File storage provider {Operation} removed blocking {PathKind} directory at {Path} for topic {Topic} partition {Partition}",
                        operation,
                        pathKind,
                        path,
                        _topicName,
                        _partition);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider {Operation} failed to remove blocking {PathKind} directory at {Path} for topic {Topic} partition {Partition}",
                        operation,
                        pathKind,
                        path,
                        _topicName,
                        _partition);
                }
            }

            private void TryDeleteBlockingSegmentFile(string path, string pathKind, string operation)
            {
                if (!File.Exists(path))
                    return;

                try
                {
                    File.Delete(path);
                    _suppressedSparseIndexes.Remove(path);
                    _logger?.LogWarning(
                        "File storage provider {Operation} removed blocking {PathKind} file at {Path} for topic {Topic} partition {Partition}",
                        operation,
                        pathKind,
                        path,
                        _topicName,
                        _partition);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider {Operation} failed to remove blocking {PathKind} file at {Path} for topic {Topic} partition {Partition}",
                        operation,
                        pathKind,
                        path,
                        _topicName,
                        _partition);
                }
            }

            private void WriteIndexEntry(long offset, long filePosition)
            {
                Span<byte> buf = stackalloc byte[16];
                BinaryPrimitives.WriteInt64BigEndian(buf, offset);
                BinaryPrimitives.WriteInt64BigEndian(buf[8..], filePosition);
                _activeIdx.Write(buf);
                _activeIdx.Flush();
            }

            private long LookupIndexPosition(SegmentInfo seg, long targetOffset)
            {
                if (ShouldSuppressSparseIndex(seg.IdxPath))
                    return 0;

                if (Directory.Exists(seg.IdxPath))
                {
                    SuppressSparseIndex(seg.IdxPath);
                    _logger?.LogWarning(
                        "File storage provider read ignored corrupt sparse index at {IndexPath} for topic {Topic} partition {Partition}",
                        seg.IdxPath,
                        _topicName,
                        _partition);
                    TryDeleteBlockingSegmentDirectory(seg.IdxPath, "segment index", "read sparse index cleanup");
                    return 0;
                }

                if (!File.Exists(seg.IdxPath))
                    return 0;

                long bestPos = 0;
                var maxLogPosition = File.Exists(seg.LogPath) ? new FileInfo(seg.LogPath).Length : 0;
                var retireSparseIndexFile = false;

                try
                {
                    using var idx = OpenSegmentIndexReader(seg.IdxPath);
                    Span<byte> buf = stackalloc byte[16];

                    while (true)
                    {
                        var read = idx.Read(buf);
                        if (read == 0)
                            break;

                        if (read != 16)
                        {
                            _logger?.LogWarning(
                                "File storage provider read skipped truncated index entry at {IndexPath} for topic {Topic} partition {Partition}",
                                seg.IdxPath,
                                _topicName,
                                _partition);
                            retireSparseIndexFile = true;
                            break;
                        }

                        var indexedOffset = BinaryPrimitives.ReadInt64BigEndian(buf);
                        var indexedPos = BinaryPrimitives.ReadInt64BigEndian(buf[8..]);
                        if (indexedOffset < 0 || indexedPos < 0 || indexedPos > maxLogPosition)
                        {
                            _logger?.LogWarning(
                                "File storage provider read skipped invalid index entry offset {IndexedOffset} position {IndexedPosition} at {IndexPath} for topic {Topic} partition {Partition}",
                                indexedOffset,
                                indexedPos,
                                seg.IdxPath,
                                _topicName,
                                _partition);
                            retireSparseIndexFile = true;
                            continue;
                        }

                        if (indexedOffset <= targetOffset)
                            bestPos = indexedPos;
                        else
                            break;
                    }
                }
                catch (Exception ex)
                {
                    SuppressSparseIndex(seg.IdxPath);
                    _logger?.LogWarning(ex,
                        "File storage provider read ignored corrupt sparse index at {IndexPath} for topic {Topic} partition {Partition}",
                        seg.IdxPath,
                        _topicName,
                        _partition);
                    TryDeleteBlockingSegmentFile(seg.IdxPath, "segment index", "read sparse index cleanup");
                    return 0;
                }

                if (retireSparseIndexFile)
                {
                    SuppressSparseIndex(seg.IdxPath);
                    TryDeleteBlockingSegmentFile(seg.IdxPath, "segment index", "read sparse index cleanup");
                }

                return bestPos;
            }

            private bool ShouldSuppressSparseIndex(string path)
            {
                if (!_suppressedSparseIndexes.Contains(path))
                    return false;

                if (File.Exists(path) || Directory.Exists(path))
                    return true;

                _suppressedSparseIndexes.Remove(path);
                return false;
            }

            private void SuppressSparseIndex(string path)
            {
                _suppressedSparseIndexes.Add(path);
            }

            private long FindSegmentBase(long offset)
            {
                long found = -1;
                foreach (var baseOff in _segments.Keys)
                {
                    if (baseOff <= offset)
                        found = baseOff;
                    else
                        break;
                }

                return found >= 0 ? found : (_segments.Count > 0 ? _segments.Keys[0] : -1);
            }

            private static int WriteRecord(FileStream destination, StoredMessage msg)
            {
                byte[]? headersUtf8 = null;
                byte[]? rented = null;

                try
                {
                    headersUtf8 = SerializeHeaders(msg.Headers);

                    var keyLength = GetUtf8Length(msg.Key);
                    var valueLength = msg.Value?.Length ?? 0;
                    var headersLength = headersUtf8?.Length ?? 0;
                    var eventTypeLength = GetUtf8Length(msg.EventType);
                    var eventIdLength = GetUtf8Length(msg.EventId);

                    var totalLength = 4 + 8 + 8
                        + 4 + keyLength
                        + 4 + valueLength
                        + 4 + headersLength
                        + 4 + eventTypeLength
                        + 4 + eventIdLength
                        + 4;

                    rented = ArrayPool<byte>.Shared.Rent(totalLength);
                    var buffer = rented.AsSpan(0, totalLength);
                    var position = 4;

                    BinaryPrimitives.WriteInt64BigEndian(buffer.Slice(position, 8), msg.Offset);
                    position += 8;
                    BinaryPrimitives.WriteInt64BigEndian(buffer.Slice(position, 8), msg.Timestamp.Ticks);
                    position += 8;

                    position += WriteString(buffer.Slice(position), msg.Key);
                    position += WriteBytes(buffer.Slice(position), msg.Value);
                    position += WriteBytes(buffer.Slice(position), headersUtf8);
                    position += WriteString(buffer.Slice(position), msg.EventType);
                    position += WriteString(buffer.Slice(position), msg.EventId);

                    var crc = ComputeSimpleCrc(buffer.Slice(4, position - 4));
                    BinaryPrimitives.WriteInt32BigEndian(buffer.Slice(position, 4), crc);
                    position += 4;
                    BinaryPrimitives.WriteInt32BigEndian(buffer.Slice(0, 4), totalLength - 4);

                    destination.Write(buffer);
                    return position;
                }
                finally
                {
                    if (rented is not null)
                        ArrayPool<byte>.Shared.Return(rented);
                }
            }

            private bool TryReadRecord(FileStream fs, out StoredMessage message, out bool skippedCorrupt)
            {
                message = null;
                skippedCorrupt = false;

                Span<byte> lengthBuffer = stackalloc byte[4];
                if (!TryReadExactly(fs, lengthBuffer))
                    return false;

                var totalLen = BinaryPrimitives.ReadInt32BigEndian(lengthBuffer);
                if (totalLen <= 0 || totalLen > 100_000_000)
                {
                    _logger?.LogWarning(
                        "File storage provider read record stopped at invalid record length {RecordLength} for topic {Topic} partition {Partition} in {PartitionDirectory}",
                        totalLen,
                        _topicName,
                        _partition,
                        _partDir);
                    return false;
                }

                byte[]? rented = null;

                try
                {
                    rented = ArrayPool<byte>.Shared.Rent(totalLen);
                    var recordBytes = rented.AsSpan(0, totalLen);
                    if (!TryReadExactly(fs, recordBytes))
                    {
                        _logger?.LogWarning(
                            "File storage provider read record stopped at truncated record data for topic {Topic} partition {Partition} in {PartitionDirectory}",
                            _topicName,
                            _partition,
                            _partDir);
                        return false;
                    }

                    if (recordBytes.Length < 4)
                    {
                        _logger?.LogWarning(
                            "File storage provider read record skipped corrupt record with missing CRC for topic {Topic} partition {Partition} in {PartitionDirectory}",
                            _topicName,
                            _partition,
                            _partDir);
                        skippedCorrupt = true;
                        return false;
                    }

                    var expectedCrc = BinaryPrimitives.ReadInt32BigEndian(recordBytes.Slice(recordBytes.Length - 4, 4));
                    var actualCrc = ComputeSimpleCrc(recordBytes.Slice(0, recordBytes.Length - 4));
                    if (expectedCrc != actualCrc)
                    {
                        _logger?.LogWarning(
                            "File storage provider read record skipped corrupt CRC for topic {Topic} partition {Partition} in {PartitionDirectory}",
                            _topicName,
                            _partition,
                            _partDir);
                        skippedCorrupt = true;
                        return false;
                    }

                    var position = 0;
                    var offset = ReadInt64(recordBytes, ref position);
                    var ticks = ReadInt64(recordBytes, ref position);

                    var key = ReadString(recordBytes, ref position);
                    var value = ReadBytes(recordBytes, ref position);
                    var headersUtf8 = ReadOptionalBuffer(recordBytes, ref position);
                    var eventType = ReadString(recordBytes, ref position);
                    var eventId = ReadString(recordBytes, ref position);

                    IReadOnlyDictionary<string, string> headers = null;
                    if (!headersUtf8.IsEmpty)
                    {
                        try
                        {
                            headers = JsonSerializer.Deserialize<Dictionary<string, string>>(headersUtf8);
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogWarning(ex,
                                "File storage provider read record treated invalid headers as empty for topic {Topic} partition {Partition} in {PartitionDirectory}",
                                _topicName,
                                _partition,
                                _partDir);
                        }
                    }

                    message = new StoredMessage
                    {
                        Offset = offset,
                        Key = key,
                        Value = value,
                        Headers = headers,
                        Timestamp = new DateTime(ticks, DateTimeKind.Utc),
                        EventType = eventType,
                        EventId = eventId
                    };

                    return true;
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider read record skipped corrupt record for topic {Topic} partition {Partition} in {PartitionDirectory}",
                        _topicName,
                        _partition,
                        _partDir);
                    skippedCorrupt = true;
                    return false;
                }
                finally
                {
                    if (rented is not null)
                        ArrayPool<byte>.Shared.Return(rented);
                }
            }

            private StoredMessage ReadLastMessageInSegment(SegmentInfo seg)
            {
                StoredMessage last = null;
                if (!TryOpenSegmentLogForRead(seg, "read last message", out var reader))
                    return null;

                using (reader)
                while (reader.Position < reader.Length)
                {
                    if (!TryReadRecord(reader, out var msg, out var skippedCorrupt))
                    {
                        if (skippedCorrupt)
                            continue;

                        break;
                    }

                    last = msg;
                }

                return last;
            }

            private StoredMessage ReadFirstMessageInSegment(SegmentInfo seg)
            {
                if (!TryOpenSegmentLogForRead(seg, "read first message", out var reader))
                    return null;

                using (reader)
                while (reader.Position < reader.Length)
                {
                    if (!TryReadRecord(reader, out var msg, out var skippedCorrupt))
                    {
                        if (skippedCorrupt)
                            continue;

                        break;
                    }

                    return msg;
                }

                return null;
            }

            private bool TryOpenSegmentLogForRead(SegmentInfo seg, string operation, out FileStream reader)
            {
                try
                {
                    reader = OpenSegmentLogReader(seg.LogPath);
                    return true;
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider {Operation} skipped unreadable segment log at {LogPath} for topic {Topic} partition {Partition}",
                        operation,
                        seg.LogPath,
                        _topicName,
                        _partition);
                    reader = null!;
                    return false;
                }
            }

            private static FileStream OpenSegmentLogWriter(string path, FileMode mode)
            {
                return new FileStream(path, new FileStreamOptions
                {
                    Mode = mode,
                    Access = FileAccess.Write,
                    Share = FileShare.ReadWrite,
                    BufferSize = SegmentLogBufferSize,
                    Options = FileOptions.None
                });
            }

            private static FileStream OpenSegmentIndexWriter(string path, FileMode mode)
            {
                return new FileStream(path, new FileStreamOptions
                {
                    Mode = mode,
                    Access = FileAccess.ReadWrite,
                    Share = FileShare.ReadWrite,
                    BufferSize = SegmentIndexBufferSize,
                    Options = FileOptions.None
                });
            }

            private static FileStream OpenSegmentLogReader(string path)
            {
                return new FileStream(path, new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.ReadWrite,
                    BufferSize = SegmentLogBufferSize,
                    Options = FileOptions.SequentialScan
                });
            }

            private static FileStream OpenSegmentIndexReader(string path)
            {
                return new FileStream(path, new FileStreamOptions
                {
                    Mode = FileMode.Open,
                    Access = FileAccess.Read,
                    Share = FileShare.ReadWrite,
                    BufferSize = SegmentIndexBufferSize,
                    Options = FileOptions.SequentialScan
                });
            }

            private static byte[]? SerializeHeaders(IReadOnlyDictionary<string, string>? headers)
            {
                if (headers is null || headers.Count == 0)
                    return null;

                return JsonSerializer.SerializeToUtf8Bytes(headers);
            }

            private static int GetUtf8Length(string? value)
            {
                return string.IsNullOrEmpty(value) ? 0 : Encoding.UTF8.GetByteCount(value);
            }

            private static int WriteString(Span<byte> destination, string? value)
            {
                if (string.IsNullOrEmpty(value))
                {
                    BinaryPrimitives.WriteInt32BigEndian(destination, 0);
                    return 4;
                }

                var byteCount = Encoding.UTF8.GetByteCount(value);
                BinaryPrimitives.WriteInt32BigEndian(destination, byteCount);
                Encoding.UTF8.GetBytes(value.AsSpan(), destination.Slice(4, byteCount));
                return 4 + byteCount;
            }

            private static int WriteBytes(Span<byte> destination, byte[]? value)
            {
                var length = value?.Length ?? 0;
                BinaryPrimitives.WriteInt32BigEndian(destination, length);
                if (length > 0)
                    value!.AsSpan().CopyTo(destination.Slice(4, length));
                return 4 + length;
            }

            private static string? ReadString(ReadOnlySpan<byte> source, ref int position)
            {
                var length = ReadInt(source, ref position);
                if (length == 0)
                    return null;

                var value = ReadBuffer(source, ref position, length);
                return Encoding.UTF8.GetString(value);
            }

            private static byte[]? ReadBytes(ReadOnlySpan<byte> source, ref int position)
            {
                var length = ReadInt(source, ref position);
                if (length == 0)
                    return null;

                var value = ReadBuffer(source, ref position, length);
                var copy = GC.AllocateUninitializedArray<byte>(value.Length);
                value.CopyTo(copy);
                return copy;
            }

            private static ReadOnlySpan<byte> ReadOptionalBuffer(ReadOnlySpan<byte> source, ref int position)
            {
                var length = ReadInt(source, ref position);
                return length == 0 ? ReadOnlySpan<byte>.Empty : ReadBuffer(source, ref position, length);
            }

            private static int ReadInt(ReadOnlySpan<byte> source, ref int position)
            {
                var value = ReadRequired(source, ref position, 4);
                return BinaryPrimitives.ReadInt32BigEndian(value);
            }

            private static long ReadInt64(ReadOnlySpan<byte> source, ref int position)
            {
                var value = ReadRequired(source, ref position, 8);
                return BinaryPrimitives.ReadInt64BigEndian(value);
            }

            private static ReadOnlySpan<byte> ReadBuffer(ReadOnlySpan<byte> source, ref int position, int length)
            {
                if (length < 0)
                    throw new InvalidDataException($"Negative payload length {length} encountered while reading persisted record.");

                return ReadRequired(source, ref position, length);
            }

            private static ReadOnlySpan<byte> ReadRequired(ReadOnlySpan<byte> source, ref int position, int length)
            {
                if (length < 0 || length > source.Length - position)
                    throw new InvalidDataException($"Unexpected end of persisted record while reading {length} bytes.");

                var value = source.Slice(position, length);
                position += length;
                return value;
            }

            private static bool TryReadExactly(FileStream stream, Span<byte> buffer)
            {
                var read = 0;
                while (read < buffer.Length)
                {
                    var count = stream.Read(buffer.Slice(read));
                    if (count == 0)
                        return false;

                    read += count;
                }

                return true;
            }

            private static int ComputeSimpleCrc(ReadOnlySpan<byte> data)
            {
                uint a = 1;
                uint b = 0;
                for (var i = 0; i < data.Length; i++)
                {
                    a = (a + data[i]) % 65521;
                    b = (b + a) % 65521;
                }

                return (int)((b << 16) | a);
            }

            private void TryDeleteFile(string path, string pathKind)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                        _suppressedSparseIndexes.Remove(path);
                        return;
                    }

                    if (Directory.Exists(path))
                    {
                        _logger?.LogWarning(
                            "File storage provider cleanup expected {PathKind} file at {Path} but found a directory for topic {Topic} partition {Partition}",
                            pathKind,
                            path,
                            _topicName,
                            _partition);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider cleanup failed to delete {PathKind} at {Path} for topic {Topic} partition {Partition}",
                        pathKind,
                        path,
                        _topicName,
                        _partition);
                }
            }

            public void Dispose()
            {
                try
                {
                    CloseActiveSegment("shutdown");
                }
                catch (Exception)
                {
                }
            }
        }

        private sealed class SegmentInfo
        {
            public long BaseOffset { get; init; }
            public string LogPath { get; init; }
            public string IdxPath { get; init; }
        }
    }
}