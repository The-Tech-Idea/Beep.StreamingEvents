using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    public sealed partial class FileBasedStorageProvider
    {
        private sealed partial class FilePartitionLog
        {
            public void PurgeOlderThan(DateTime cutoff)
            {
                lock (_lock)
                {
                    var toRemove = new List<long>();
                    foreach (var kvp in _segments)
                    {
                        if (kvp.Key == _activeBaseOffset)
                            continue;

                        var lastMsg = ReadLastMessageInSegment(kvp.Value);
                        if (lastMsg != null && lastMsg.Timestamp < cutoff)
                            toRemove.Add(kvp.Key);
                    }

                    foreach (var baseOff in toRemove)
                    {
                        if (_segments.TryGetValue(baseOff, out var seg))
                        {
                            _segments.Remove(baseOff);
                            TryDeleteFile(seg.LogPath, "segment log");
                            TryDeleteFile(seg.IdxPath, "segment index");
                        }
                    }

                    if (_segments.Count > 0)
                    {
                        var firstSeg = _segments.Values[0];
                        var first = ReadFirstMessageInSegment(firstSeg);
                        _earliestOffset = first?.Offset ?? -1;
                    }
                    else
                    {
                        _earliestOffset = -1;
                    }
                }
            }

            public void Compact()
            {
                lock (_lock)
                {
                    var allMessages = new List<StoredMessage>();
                    foreach (var seg in _segments.Values)
                    {
                        if (!TryOpenSegmentLogForRead(seg, "compaction rewrite", out var reader))
                            continue;

                        using (reader)
                        {
                            while (reader.Position < reader.Length)
                            {
                                if (!TryReadRecord(reader, out var msg, out var skippedCorrupt))
                                {
                                    if (skippedCorrupt)
                                        continue;

                                    break;
                                }

                                allMessages.Add(msg);
                            }
                        }
                    }

                    var compacted = allMessages
                        .Where(m => m.Key != null)
                        .GroupBy(m => m.Key)
                        .Select(g => g.Last())
                        .Concat(allMessages.Where(m => m.Key == null))
                        .OrderBy(m => m.Offset)
                        .ToList();

                    CloseActiveSegment("compaction rewrite");

                    foreach (var seg in _segments.Values)
                    {
                        TryDeleteFile(seg.LogPath, "segment log");
                        TryDeleteFile(seg.IdxPath, "segment index");
                    }
                    _segments.Clear();

                    _nextOffset = 0;
                    _earliestOffset = -1;
                    PrepareSegmentOpenTarget(0, "compaction");
                    OpenNewSegment(0);

                    foreach (var msg in compacted)
                    {
                        msg.Offset = _nextOffset++;
                        if (_earliestOffset < 0)
                            _earliestOffset = msg.Offset;

                        var filePos = _activeLog.Position;
                        var recordLength = WriteRecord(_activeLog, msg);

                        _bytesSinceLastIndex += recordLength;
                        if (_bytesSinceLastIndex >= _indexIntervalBytes)
                        {
                            WriteIndexEntry(msg.Offset, filePos);
                            _bytesSinceLastIndex = 0;
                        }

                        if (_activeLog.Length >= _maxSegmentBytes)
                        {
                            try
                            {
                                PrepareSegmentOpenTarget(_nextOffset, "compaction");
                                RollSegment();
                            }
                            catch (Exception ex)
                            {
                                _logger?.LogWarning(ex,
                                    "File storage provider compaction preserved rewritten record at offset {Offset} but failed to roll segment for topic {Topic} partition {Partition}",
                                    msg.Offset,
                                    _topicName,
                                    _partition);
                            }
                        }
                    }

                    FlushActiveLog("compaction rewrite");
                }
            }

            public void PurgeByCount(long maxCount)
            {
                lock (_lock)
                {
                    var total = CountAllMessages();
                    if (total <= maxCount)
                        return;

                    var toRemove = total - maxCount;
                    var segKeysToDelete = new List<long>();

                    foreach (var kvp in _segments)
                    {
                        if (kvp.Key == _activeBaseOffset)
                            break;

                        var segCount = CountMessagesInSegment(kvp.Value);
                        if (segCount <= toRemove)
                        {
                            segKeysToDelete.Add(kvp.Key);
                            toRemove -= segCount;
                        }
                        else
                        {
                            break;
                        }
                    }

                    foreach (var baseOff in segKeysToDelete)
                    {
                        if (_segments.TryGetValue(baseOff, out var seg))
                        {
                            _segments.Remove(baseOff);
                            TryDeleteFile(seg.LogPath, "segment log");
                            TryDeleteFile(seg.IdxPath, "segment index");
                        }
                    }

                    UpdateEarliestOffset();
                }
            }

            public long PurgeOldestSegment()
            {
                lock (_lock)
                {
                    if (_segments.Count <= 1)
                        return 0;

                    var oldest = _segments.Values[0];
                    if (oldest.BaseOffset == _activeBaseOffset && _segments.Count > 1)
                        oldest = _segments.Values[1];
                    if (oldest.BaseOffset == _activeBaseOffset)
                        return 0;

                    long size = 0;
                    if (File.Exists(oldest.LogPath))
                        size = new FileInfo(oldest.LogPath).Length;

                    _segments.Remove(oldest.BaseOffset);
                    TryDeleteFile(oldest.LogPath, "segment log");
                    TryDeleteFile(oldest.IdxPath, "segment index");
                    UpdateEarliestOffset();
                    return size;
                }
            }

            public long TotalSizeBytes
            {
                get
                {
                    lock (_lock)
                    {
                        long total = 0;
                        foreach (var seg in _segments.Values)
                        {
                            if (File.Exists(seg.LogPath))
                                total += new FileInfo(seg.LogPath).Length;
                        }

                        return total;
                    }
                }
            }

            public IReadOnlyList<HotSegmentDescriptor> GetClosedSegments(string topic, int partition)
            {
                lock (_lock)
                {
                    var segments = new List<HotSegmentDescriptor>();
                    foreach (var segment in _segments.Values)
                    {
                        if (segment.BaseOffset == _activeBaseOffset)
                            continue;

                        var first = ReadFirstMessageInSegment(segment);
                        var last = ReadLastMessageInSegment(segment);
                        if (first is null || last is null)
                            continue;

                        segments.Add(new HotSegmentDescriptor
                        {
                            Topic = topic,
                            Partition = partition,
                            SegmentId = $"segment-{segment.BaseOffset}",
                            StartOffset = first.Offset,
                            EndOffset = last.Offset,
                            SizeBytes = File.Exists(segment.LogPath) ? new FileInfo(segment.LogPath).Length : 0,
                            CreatedAt = first.Timestamp == default
                                ? File.GetCreationTimeUtc(segment.LogPath)
                                : new DateTimeOffset(first.Timestamp),
                        });
                    }

                    return segments;
                }
            }

            private long CountAllMessages()
            {
                long count = 0;
                foreach (var seg in _segments.Values)
                    count += CountMessagesInSegment(seg);

                return count;
            }

            private long CountMessagesInSegment(SegmentInfo seg)
            {
                long count = 0;
                if (!TryOpenSegmentLogForRead(seg, "count messages", out var reader))
                    return 0;

                using (reader)
                {
                    while (reader.Position < reader.Length)
                    {
                        if (!TryReadRecord(reader, out _, out var skippedCorrupt))
                        {
                            if (skippedCorrupt)
                                continue;

                            break;
                        }

                        count++;
                    }
                }

                return count;
            }

            private void UpdateEarliestOffset()
            {
                if (_segments.Count > 0)
                {
                    _earliestOffset = -1;
                    foreach (var segment in _segments.Values)
                    {
                        var first = ReadFirstMessageInSegment(segment);
                        if (first != null)
                        {
                            _earliestOffset = first.Offset;
                            return;
                        }
                    }
                }
                else
                {
                    _earliestOffset = -1;
                }
            }
        }
    }
}