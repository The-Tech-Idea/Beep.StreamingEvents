using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        private sealed partial class FilePartitionLog : IDisposable
        {
            private readonly string _partDir;
            private readonly string _topicName;
            private readonly int _partition;
            private readonly long _maxSegmentBytes;
            private readonly int _indexIntervalBytes;
            private readonly ILogger<FileBasedStorageProvider>? _logger;
            private readonly object _lock = new();

            private long _nextOffset;
            private long _earliestOffset = -1;

            private FileStream _activeLog;
            private FileStream _activeIdx;
            private long _activeBaseOffset;
            private long _bytesSinceLastIndex;

            private readonly SortedList<long, SegmentInfo> _segments = new();
            private readonly HashSet<string> _suppressedSparseIndexes = new(StringComparer.OrdinalIgnoreCase);

            public long LatestOffset
            {
                get { lock (_lock) return _nextOffset - 1; }
            }

            public long EarliestOffset
            {
                get { lock (_lock) return _earliestOffset; }
            }

            public FilePartitionLog(
                string partDir,
                string topicName,
                int partition,
                long maxSegmentBytes,
                int indexIntervalBytes,
                ILogger<FileBasedStorageProvider>? logger)
            {
                _partDir = partDir;
                _topicName = topicName;
                _partition = partition;
                _maxSegmentBytes = maxSegmentBytes;
                _indexIntervalBytes = indexIntervalBytes;
                _logger = logger;
            }

            public void Recover()
            {
                lock (_lock)
                {
                    foreach (var logFile in Directory.EnumerateFileSystemEntries(_partDir, "segment-*.log"))
                    {
                        var baseName = Path.GetFileNameWithoutExtension(logFile);
                        if (!long.TryParse(baseName.Replace("segment-", ""), out var baseOffset))
                            continue;

                        var idxFile = Path.Combine(_partDir, $"segment-{baseOffset}.idx");
                        _segments[baseOffset] = new SegmentInfo
                        {
                            BaseOffset = baseOffset,
                            LogPath = logFile,
                            IdxPath = idxFile
                        };
                    }

                    if (_segments.Count == 0)
                    {
                        PrepareSegmentOpenTarget(0, "recovery");
                        OpenNewSegment(0);
                        return;
                    }

                    while (_segments.Count > 0)
                    {
                        _earliestOffset = _segments.Keys[0];
                        var lastSeg = _segments.Values[_segments.Count - 1];

                        long highestOffset;
                        try
                        {
                            highestOffset = lastSeg.BaseOffset - 1;
                            using var reader = OpenSegmentLogReader(lastSeg.LogPath);
                            while (reader.Position < reader.Length)
                            {
                                if (!TryReadRecord(reader, out var msg, out var skippedCorrupt))
                                {
                                    if (skippedCorrupt)
                                        continue;

                                    break;
                                }

                                highestOffset = msg.Offset;
                            }
                        }
                        catch (Exception ex)
                        {
                            _segments.Remove(lastSeg.BaseOffset);
                            _logger?.LogWarning(ex,
                                "File storage provider recovery skipped unreadable last segment base offset {BaseOffset} at {LogPath} for topic {Topic} partition {Partition}",
                                lastSeg.BaseOffset,
                                lastSeg.LogPath,
                                _topicName,
                                _partition);
                            TryDeleteBlockingSegmentDirectory(lastSeg.LogPath, "segment log", "recovery tail cleanup");
                            TryDeleteBlockingSegmentDirectory(lastSeg.IdxPath, "segment index", "recovery tail cleanup");
                            continue;
                        }

                        _nextOffset = highestOffset + 1;

                        try
                        {
                            _activeBaseOffset = lastSeg.BaseOffset;
                            _activeLog = OpenSegmentLogWriter(lastSeg.LogPath, FileMode.Append);
                            _activeIdx = OpenSegmentIndexWriter(lastSeg.IdxPath, FileMode.OpenOrCreate);
                            _activeIdx.Seek(0, SeekOrigin.End);
                            _bytesSinceLastIndex = 0;
                            return;
                        }
                        catch (Exception ex)
                        {
                            try
                            {
                                _activeLog?.Dispose();
                            }
                            catch
                            {
                            }

                            try
                            {
                                _activeIdx?.Dispose();
                            }
                            catch
                            {
                            }

                            _activeLog = null;
                            _activeIdx = null;

                            _logger?.LogWarning(ex,
                                "File storage provider recovery failed to reopen last segment base offset {BaseOffset} at {LogPath} and {IndexPath} for topic {Topic} partition {Partition}; opening a new segment at offset {NextOffset}",
                                lastSeg.BaseOffset,
                                lastSeg.LogPath,
                                lastSeg.IdxPath,
                                _topicName,
                                _partition,
                                _nextOffset);

                            TryDeleteBlockingSegmentDirectory(lastSeg.LogPath, "segment log", "recovery reopen cleanup");
                            TryDeleteBlockingSegmentDirectory(lastSeg.IdxPath, "segment index", "recovery reopen cleanup");
                            PrepareSegmentOpenTarget(_nextOffset, "recovery");
                            OpenNewSegment(_nextOffset);
                            return;
                        }
                    }

                    _earliestOffset = -1;
                    _nextOffset = 0;
                    PrepareSegmentOpenTarget(0, "recovery");
                    OpenNewSegment(0);
                }
            }

            public long Append(StoredMessage message)
            {
                lock (_lock)
                {
                    if (_activeLog == null)
                    {
                        PrepareSegmentOpenTarget(_nextOffset, "append");
                        OpenNewSegment(_nextOffset);
                    }

                    var assigned = _nextOffset;
                    message.Offset = assigned;
                    var filePos = _activeLog.Position;

                    var recordLength = WriteRecord(_activeLog, message);
                    try
                    {
                        _activeLog.Flush();
                    }
                    catch (Exception ex)
                    {
                        HandleAppendFlushFailure(assigned, ex);
                        throw;
                    }

                    _bytesSinceLastIndex += recordLength;
                    if (_bytesSinceLastIndex >= _indexIntervalBytes)
                    {
                        try
                        {
                            WriteIndexEntry(_nextOffset, filePos);
                            _bytesSinceLastIndex = 0;
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogWarning(ex,
                                "File storage provider append preserved written record at offset {Offset} but failed to write sparse index entry at position {FilePosition} for topic {Topic} partition {Partition}",
                                assigned,
                                filePos,
                                _topicName,
                                _partition);
                        }
                    }

                    if (_earliestOffset < 0)
                        _earliestOffset = assigned;

                    _nextOffset = assigned + 1;

                    if (_activeLog.Length >= _maxSegmentBytes)
                    {
                        try
                        {
                            PrepareSegmentOpenTarget(_nextOffset, "append");
                            RollSegment();
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogWarning(ex,
                                "File storage provider append preserved written record at offset {Offset} but failed to roll segment for topic {Topic} partition {Partition}",
                                assigned,
                                _topicName,
                                _partition);
                        }
                    }

                    return assigned;
                }
            }

            private void HandleAppendFlushFailure(long assignedOffset, Exception ex)
            {
                if (_earliestOffset < 0)
                    _earliestOffset = assignedOffset;

                if (_nextOffset <= assignedOffset)
                    _nextOffset = assignedOffset + 1;

                _logger?.LogWarning(ex,
                    "File storage provider append may have already written record at offset {Offset} but failed to flush active segment log for topic {Topic} partition {Partition}; abandoning active segment until the next append",
                    assignedOffset,
                    _topicName,
                    _partition);

                AbandonActiveSegment();
            }

            private void AbandonActiveSegment()
            {
                var activeLog = _activeLog;
                var activeIdx = _activeIdx;
                _activeLog = null;
                _activeIdx = null;

                try
                {
                    activeLog?.Dispose();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider append recovery failed to abandon active segment log for topic {Topic} partition {Partition}",
                        _topicName,
                        _partition);
                }

                try
                {
                    activeIdx?.Dispose();
                }
                catch (ObjectDisposedException)
                {
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex,
                        "File storage provider append recovery failed to abandon active segment index for topic {Topic} partition {Partition}",
                        _topicName,
                        _partition);
                }
            }

            public IReadOnlyList<StoredMessage> Read(long fromOffset, int maxCount)
            {
                lock (_lock)
                {
                    if (_nextOffset == 0 || fromOffset > _nextOffset - 1)
                        return Array.Empty<StoredMessage>();

                    var results = new List<StoredMessage>(maxCount);

                    var segBase = FindSegmentBase(fromOffset);
                    if (segBase < 0)
                        return Array.Empty<StoredMessage>();

                    var segIdx = _segments.IndexOfKey(segBase);
                    for (var s = segIdx; s < _segments.Count && results.Count < maxCount; s++)
                    {
                        var seg = _segments.Values[s];
                        var seekPos = LookupIndexPosition(seg, fromOffset);

                        if (!TryOpenSegmentLogForRead(seg, "read", out var reader))
                            continue;

                        using (reader)
                        {
                            reader.Seek(seekPos, SeekOrigin.Begin);

                            while (reader.Position < reader.Length && results.Count < maxCount)
                            {
                                if (!TryReadRecord(reader, out var msg, out var skippedCorrupt))
                                {
                                    if (skippedCorrupt)
                                        continue;

                                    break;
                                }

                                if (msg.Offset >= fromOffset)
                                    results.Add(msg);
                            }
                        }

                        fromOffset = long.MinValue;
                    }

                    return results;
                }
            }
        }
    }
}