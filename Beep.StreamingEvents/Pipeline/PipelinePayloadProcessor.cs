using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// High-throughput payload processing built on <see cref="PipeReader"/> / <see cref="PipeWriter"/>.
    /// <para>
    /// Optimised for payloads that are large, binary, or arrive as streaming byte sequences
    /// (e.g. broker batch payloads, NDJSON response bodies, binary protocol frames).
    /// </para>
    /// Use for payloads roughly larger than 16 KB; prefer direct serialization for small events.
    /// Pipeline buffers are always disposed via the internal <see cref="Pipe"/>; callers
    /// do not need to manage memory manually unless consuming raw frame owners.
    /// </summary>
    public sealed class PipelinePayloadProcessor : IDisposable
    {
        private readonly Pipe _pipe;
        private bool _disposed;

        public PipelinePayloadProcessor(PipeOptions? options = null)
        {
            _pipe = new Pipe(options ?? PipeOptions.Default);
        }

        /// <summary>Write side of the pipe. Feed raw bytes here.</summary>
        public PipeWriter Writer => _pipe.Writer;

        /// <summary>Read side of the pipe. Consume frames here.</summary>
        public PipeReader Reader => _pipe.Reader;

        // ── Feed ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Copies all bytes from <paramref name="source"/> into the pipe in a streaming,
        /// zero-copy-friendly manner and signals pipe completion when the source ends.
        /// Run concurrently with any Read* method.
        /// </summary>
        public async Task FeedFromStreamAsync(Stream source, CancellationToken cancellationToken = default)
        {
            try
            {
                await source.CopyToAsync(_pipe.Writer, cancellationToken).ConfigureAwait(false);
                _pipe.Writer.Complete();
            }
            catch (Exception ex)
            {
                _pipe.Writer.Complete(ex);
            }
        }

        /// <summary>
        /// Writes a single payload buffer and flushes.
        /// Useful when the full payload is already in memory.
        /// Caller must call <c>Writer.Complete()</c> when all writes are done.
        /// </summary>
        public async ValueTask WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
        {
            await _pipe.Writer.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await _pipe.Writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        // ── Read — NDJSON ─────────────────────────────────────────────────────────

        /// <summary>
        /// Reads newline-delimited JSON (NDJSON / <c>application/x-ndjson</c>) frames
        /// from the pipe and deserializes each line.
        /// <para>
        /// Run concurrently with <see cref="FeedFromStreamAsync"/> or complete the writer
        /// before calling to process a fully buffered payload.
        /// </para>
        /// Incremental flushing keeps time-to-first-item low and peak memory usage minimal.
        /// </summary>
        public async IAsyncEnumerable<T> ReadNdjsonAsync<T>(
            JsonSerializerOptions? jsonOptions = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            while (true)
            {
                ReadResult result = await _pipe.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                ReadOnlySequence<byte> buffer = result.Buffer;

                SequencePosition consumed = buffer.Start;
                SequencePosition examined = buffer.End;

                while (TryReadLine(ref buffer, out ReadOnlySequence<byte> line))
                {
                    consumed = buffer.Start;
                    if (line.IsEmpty) continue;

                    T? item = DeserializeLine<T>(line, jsonOptions);
                    if (item is not null)
                        yield return item;
                }

                _pipe.Reader.AdvanceTo(consumed, examined);
                if (result.IsCompleted) break;
            }

            _pipe.Reader.Complete();
        }

        // ── Read — fixed-size frames ──────────────────────────────────────────────

        /// <summary>
        /// Reads fixed-size binary frames from the pipe.
        /// Each frame is returned as a pooled <see cref="IMemoryOwner{Byte}"/> with the
        /// used length.  The caller <b>must</b> dispose each owner to return the buffer
        /// to <see cref="MemoryPool{Byte}.Shared"/>.
        /// </summary>
        public async IAsyncEnumerable<(IMemoryOwner<byte> Buffer, int Length)> ReadFramesAsync(
            int frameSize,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (frameSize <= 0) throw new ArgumentOutOfRangeException(nameof(frameSize));

            while (true)
            {
                ReadResult result = await _pipe.Reader.ReadAtLeastAsync(frameSize, cancellationToken).ConfigureAwait(false);
                ReadOnlySequence<byte> buffer = result.Buffer;

                SequencePosition consumed = buffer.Start;

                while (buffer.Length >= frameSize)
                {
                    ReadOnlySequence<byte> slice = buffer.Slice(0, frameSize);
                    IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.Rent(frameSize);
                    slice.CopyTo(owner.Memory.Span);
                    consumed = slice.End;
                    buffer   = buffer.Slice(consumed);
                    yield return (owner, frameSize);
                }

                _pipe.Reader.AdvanceTo(consumed, buffer.End);
                if (result.IsCompleted) break;
            }

            _pipe.Reader.Complete();
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        private static bool TryReadLine(ref ReadOnlySequence<byte> buffer, out ReadOnlySequence<byte> line)
        {
            SequencePosition? newline = buffer.PositionOf((byte)'\n');
            if (newline is null) { line = default; return false; }

            // Exclude the newline character itself
            line   = buffer.Slice(0, newline.Value);
            buffer = buffer.Slice(buffer.GetPosition(1, newline.Value));
            return true;
        }

        private static T? DeserializeLine<T>(ReadOnlySequence<byte> line, JsonSerializerOptions? opts)
        {
            if (line.IsSingleSegment)
                return JsonSerializer.Deserialize<T>(line.First.Span, opts);

            // Multi-segment path: rent a temporary contiguous buffer
            int length = (int)line.Length;
            byte[] rented = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                line.CopyTo(rented);
                return JsonSerializer.Deserialize<T>(rented.AsSpan(0, length), opts);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _pipe.Writer.Complete();
            _pipe.Reader.Complete();
        }
    }
}
