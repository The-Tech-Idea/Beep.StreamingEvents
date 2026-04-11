using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

// NOTE: This file uses only BCL types (IObservable<T>, IObserver<T>, Channel<T>).
//       No System.Reactive (Rx.NET) NuGet package dependency required.

namespace TheTechIdea.Beep.StreamandEvents
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Public bridge — conversions between IAsyncEnumerable, IObservable, Channel
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Bridges between <see cref="IAsyncEnumerable{T}"/>, <see cref="IObservable{T}"/>,
    /// <see cref="ChannelReader{T}"/> and <see cref="IReactiveEventStream{T}"/>.
    /// Does not require the System.Reactive (Rx.NET) NuGet package.
    /// </summary>
    /// <remarks>
    /// <para><b>R3-P5-03 G-5 — exception swallowing:</b> Bridge methods such as
    /// <c>ToObservable</c> and <c>ToAsyncEnumerable</c> route exceptions to
    /// <c>observer.OnError</c> / rethrow respectively, but the underlying
    /// <c>IReactiveEventStream</c> (<see cref="DefaultReactiveEventStream{T}"/>)
    /// catches and logs subscriber exceptions without propagating them, so a
    /// faulting subscriber does not surface errors to the bridge caller.</para>
    /// </remarks>
    public sealed class ReactiveStreamBridge
    {
        /// <summary>Wraps an async-enumerable as a hot observable that pushes items on a background task.</summary>
        public static IObservable<T> ToObservable<T>(IAsyncEnumerable<T> source, CancellationToken ct = default)
            => FuncObservable<T>.Create(observer =>
            {
                var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await foreach (var item in source.WithCancellation(cts.Token).ConfigureAwait(false))
                            observer.OnNext(item);
                        observer.OnCompleted();
                    }
                    catch (OperationCanceledException) { observer.OnCompleted(); }
                    catch (Exception ex)               { observer.OnError(ex); }
                }, cts.Token);
                return cts;
            });

        /// <summary>
        /// Subscribes to an observable and exposes items via a bounded channel as an async-enumerable.
        /// </summary>
        public static IAsyncEnumerable<T> ToAsyncEnumerable<T>(IObservable<T> source, CancellationToken ct = default)
        {
            var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(256)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true
            });
            var observer = new ChannelObserver<T>(channel.Writer);
            var sub = source.Subscribe(observer);
            ct.Register(() =>
            {
                observer.Dispose();
                sub.Dispose();
                channel.Writer.TryComplete();
            });
            return channel.Reader.ReadAllAsync(ct);
        }

        /// <summary>Converts a channel reader to a hot observable.</summary>
        public static IObservable<T> ToObservable<T>(ChannelReader<T> reader, CancellationToken ct = default)
            => ToObservable(reader.ReadAllAsync(ct), ct);

        /// <summary>
        /// Creates a channel writer that forwards each written item to <paramref name="observer"/>.
        /// </summary>
        public static ChannelWriter<T> ToChannelWriter<T>(IObserver<T> observer, int capacity = 256)
        {
            var channel = Channel.CreateBounded<T>(capacity);
            _ = Task.Run(async () =>
            {
                try
                {
                    await foreach (var item in channel.Reader.ReadAllAsync().ConfigureAwait(false))
                        observer.OnNext(item);
                    observer.OnCompleted();
                }
                catch (Exception ex) { observer.OnError(ex); }
            });
            return channel.Writer;
        }

        /// <summary>Wraps an async-enumerable as a <see cref="IReactiveEventStream{T}"/>.</summary>
        public static IReactiveEventStream<T> CreateReactiveStream<T>(
            IAsyncEnumerable<T> source,
            CancellationToken ct = default)
            => new DefaultReactiveEventStream<T>(ToObservable(source, ct), ct);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // DefaultReactiveEventStream<T> — fluent operator chain
    // ═══════════════════════════════════════════════════════════════════════════

    internal sealed class DefaultReactiveEventStream<T> : IReactiveEventStream<T>
    {
        private readonly IObservable<T> _inner;
        private readonly CancellationToken _ct;

        internal DefaultReactiveEventStream(IObservable<T> inner, CancellationToken ct)
        {
            _inner = inner;
            _ct    = ct;
        }

        /// <summary>Extracts or wraps an <see cref="IReactiveEventStream{TItem}"/> as <see cref="IObservable{TItem}"/>.</summary>
        private static IObservable<TItem> ObsOf<TItem>(IReactiveEventStream<TItem> stream, CancellationToken ct)
            => stream is DefaultReactiveEventStream<TItem> d
                ? d._inner
                : ReactiveStreamBridge.ToObservable(stream.ToAsyncEnumerable(ct), ct);

        // ── Filtering / Mapping ───────────────────────────────────────────────

        public IReactiveEventStream<T> Where(Func<T, bool> predicate)
            => Wrap(FuncObservable<T>.Create(obs =>
                _inner.Subscribe(new LambdaObserver<T>(
                    onNext:      v  => { if (predicate(v)) obs.OnNext(v); },
                    onError:     obs.OnError,
                    onCompleted: obs.OnCompleted))));

        public IReactiveEventStream<TOut> Select<TOut>(Func<T, TOut> selector)
            => WrapOut<TOut>(FuncObservable<TOut>.Create(obs =>
                _inner.Subscribe(new LambdaObserver<T>(
                    onNext: v =>
                    {
                        try   { obs.OnNext(selector(v)); }
                        catch (Exception ex) { obs.OnError(ex); }
                    },
                    onError:     obs.OnError,
                    onCompleted: obs.OnCompleted))));

        public IReactiveEventStream<TOut> SelectMany<TOut>(Func<T, IAsyncEnumerable<TOut>> selector)
            => WrapOut<TOut>(FuncObservable<TOut>.Create(obs =>
            {
                var pending   = 0;
                var completed = false;

                return _inner.Subscribe(new LambdaObserver<T>(
                    onNext: item =>
                    {
                        Interlocked.Increment(ref pending);
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await foreach (var x in selector(item).WithCancellation(_ct).ConfigureAwait(false))
                                    obs.OnNext(x);
                            }
                            catch (Exception ex) { obs.OnError(ex); }
                            finally
                            {
                                if (Interlocked.Decrement(ref pending) == 0 && Volatile.Read(ref completed))
                                    obs.OnCompleted();
                            }
                        }, _ct);
                    },
                    onError: obs.OnError,
                    onCompleted: () =>
                    {
                        Volatile.Write(ref completed, true);
                        if (Volatile.Read(ref pending) == 0) obs.OnCompleted();
                    }));
            }));

        // ── Windowing ─────────────────────────────────────────────────────────

        public IReactiveEventStream<IList<T>> Buffer(RxWindowPolicy policy)
            => WrapOut<IList<T>>(FuncObservable<IList<T>>.Create(obs =>
            {
                var cts    = CancellationTokenSource.CreateLinkedTokenSource(_ct);
                var buf    = new List<T>();
                var gate   = new object();

                if (policy.Mode == RxWindowMode.Count && policy.MaxCount.HasValue)
                {
                    // Count-based: emit as soon as count reached
                    var sub = _inner.Subscribe(new LambdaObserver<T>(
                        onNext: v =>
                        {
                            IList<T>? emit = null;
                            lock (gate)
                            {
                                buf.Add(v);
                                if (buf.Count >= policy.MaxCount!.Value)
                                {
                                    emit = buf.ToArray();
                                    buf.Clear();
                                }
                            }
                            if (emit != null) obs.OnNext(emit);
                        },
                        onError: obs.OnError,
                        onCompleted: () =>
                        {
                            lock (gate) { if (buf.Count > 0) obs.OnNext(buf.ToArray()); }
                            obs.OnCompleted();
                        }));

                    return new CompositeDisposable(sub, cts);
                }
                else
                {
                    // Time-based tumbling
                    var sub = _inner.Subscribe(new LambdaObserver<T>(
                        onNext:  v  => { lock (gate) buf.Add(v); },
                        onError: ex => { cts.Cancel(); obs.OnError(ex); },
                        onCompleted: () =>
                        {
                            cts.Cancel();
                            lock (gate) { if (buf.Count > 0) obs.OnNext(buf.ToArray()); }
                            obs.OnCompleted();
                        }));

                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            while (!cts.Token.IsCancellationRequested)
                            {
                                await Task.Delay(policy.WindowSize, cts.Token).ConfigureAwait(false);
                                IList<T>? emit;
                                lock (gate)
                                {
                                    if (buf.Count == 0) continue;
                                    emit = buf.ToArray();
                                    buf.Clear();
                                }
                                obs.OnNext(emit);
                            }
                        }
                        catch (OperationCanceledException) { }
                    }, cts.Token);

                    return new CompositeDisposable(sub, cts);
                }
            }));

        // ── Rate-limiting ─────────────────────────────────────────────────────

        public IReactiveEventStream<T> Throttle(RxThrottlePolicy policy)
        {
            switch (policy.Mode)
            {
                case RxThrottleMode.Throttle:
                    // Leading edge: emit first item; suppress subsequent for DueTime
                    return Wrap(FuncObservable<T>.Create(obs =>
                    {
                        DateTimeOffset? lastEmit = null;
                        var gate = new object();
                        return _inner.Subscribe(new LambdaObserver<T>(
                            onNext: v =>
                            {
                                var now = DateTimeOffset.UtcNow;
                                bool emit;
                                lock (gate)
                                {
                                    emit = lastEmit == null || (now - lastEmit.Value) >= policy.DueTime;
                                    if (emit) lastEmit = now;
                                }
                                if (emit) obs.OnNext(v);
                            },
                            onError: obs.OnError, onCompleted: obs.OnCompleted));
                    }));

                case RxThrottleMode.Debounce:
                    // Trailing edge: emit last item after source silent for DueTime
                    return Wrap(FuncObservable<T>.Create(obs =>
                    {
                        var cts  = CancellationTokenSource.CreateLinkedTokenSource(_ct);
                        CancellationTokenSource? pendingCts = null;
                        var gate = new object();

                        var sub = _inner.Subscribe(new LambdaObserver<T>(
                            onNext: v =>
                            {
                                CancellationTokenSource? old;
                                CancellationTokenSource curr;
                                lock (gate)
                                {
                                    old       = pendingCts;
                                    curr      = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                                    pendingCts = curr;
                                }
                                old?.Cancel();
                                old?.Dispose();
                                var captured = v;
                                _ = Task.Delay(policy.DueTime, curr.Token)
                                    .ContinueWith(t =>
                                    {
                                        if (!t.IsCanceled) obs.OnNext(captured);
                                    }, TaskContinuationOptions.ExecuteSynchronously);
                            },
                            onError: ex => { cts.Cancel(); obs.OnError(ex); },
                            onCompleted: obs.OnCompleted));

                        return new CompositeDisposable(sub, cts);
                    }));

                default: // Sample — periodic emission of latest value
                    return Wrap(FuncObservable<T>.Create(obs =>
                    {
                        var cts      = CancellationTokenSource.CreateLinkedTokenSource(_ct);
                        T    latest  = default!;
                        bool hasVal  = false;
                        var  gate    = new object();

                        var sub = _inner.Subscribe(new LambdaObserver<T>(
                            onNext: v  => { lock (gate) { latest = v; hasVal = true; } },
                            onError: ex => { cts.Cancel(); obs.OnError(ex); },
                            onCompleted: obs.OnCompleted));

                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                while (!cts.Token.IsCancellationRequested)
                                {
                                    await Task.Delay(policy.DueTime, cts.Token).ConfigureAwait(false);
                                    T val;
                                    lock (gate)
                                    {
                                        if (!hasVal) continue;
                                        val   = latest;
                                        hasVal = false;
                                    }
                                    obs.OnNext(val);
                                }
                            }
                            catch (OperationCanceledException) { }
                        }, cts.Token);

                        return new CompositeDisposable(sub, cts);
                    }));
            }
        }

        public IReactiveEventStream<T> DistinctUntilChanged(Func<T, object>? keySelector = null)
            => Wrap(FuncObservable<T>.Create(obs =>
            {
                object? lastKey = null;
                bool    first   = true;
                var     gate    = new object();
                return _inner.Subscribe(new LambdaObserver<T>(
                    onNext: v =>
                    {
                        var  curKey = keySelector != null ? keySelector(v) : (object?)v ?? new object();
                        bool emit;
                        lock (gate)
                        {
                            emit    = first || !Equals(lastKey, curKey);
                            first   = false;
                            lastKey = curKey;
                        }
                        if (emit) obs.OnNext(v);
                    },
                    onError: obs.OnError, onCompleted: obs.OnCompleted));
            }));

        // ── Combining ─────────────────────────────────────────────────────────

        public IReactiveEventStream<T> Merge(IReactiveEventStream<T> other)
            => Wrap(FuncObservable<T>.Create(obs =>
            {
                var remaining = 2;
                var terminated = 0;
                IDisposable? sub1 = null;
                IDisposable? sub2 = null;

                void DisposeBoth()
                {
                    sub1?.Dispose();
                    sub2?.Dispose();
                }

                void Fail(Exception ex)
                {
                    if (Interlocked.Exchange(ref terminated, 1) != 0)
                        return;

                    try
                    {
                        DisposeBoth();
                    }
                    finally
                    {
                        obs.OnError(ex);
                    }
                }

                void Complete()
                {
                    if (Interlocked.Decrement(ref remaining) != 0)
                        return;

                    if (Interlocked.Exchange(ref terminated, 1) != 0)
                        return;

                    try
                    {
                        DisposeBoth();
                    }
                    finally
                    {
                        obs.OnCompleted();
                    }
                }

                sub1 = _inner.Subscribe(new LambdaObserver<T>(obs.OnNext, Fail, Complete));
                if (Volatile.Read(ref terminated) == 0)
                {
                    sub2 = ObsOf(other, _ct).Subscribe(new LambdaObserver<T>(obs.OnNext, Fail, Complete));
                    if (Volatile.Read(ref terminated) != 0)
                    {
                        sub2.Dispose();
                        sub2 = null;
                    }
                }

                return new CompositeDisposable(sub1, sub2);
            }));

        public IReactiveEventStream<TOut> Zip<TOther, TOut>(
            IReactiveEventStream<TOther> other,
            Func<T, TOther, TOut> resultSelector)
            => WrapOut<TOut>(FuncObservable<TOut>.Create(obs =>
            {
                var qL = new Queue<T>();
                var qR = new Queue<TOther>();
                var gate = new object();
                var doneL = false;
                var doneR = false;
                var terminated = 0;
                IDisposable? sub1 = null;
                IDisposable? sub2 = null;

                void DisposeBoth()
                {
                    sub1?.Dispose();
                    sub2?.Dispose();
                }

                void Fail(Exception ex)
                {
                    if (Interlocked.Exchange(ref terminated, 1) != 0)
                        return;

                    try
                    {
                        DisposeBoth();
                    }
                    finally
                    {
                        obs.OnError(ex);
                    }
                }

                void Complete()
                {
                    if (Interlocked.Exchange(ref terminated, 1) != 0)
                        return;

                    try
                    {
                        DisposeBoth();
                    }
                    finally
                    {
                        obs.OnCompleted();
                    }
                }

                void TryEmit()
                {
                    if (Volatile.Read(ref terminated) != 0)
                        return;

                    while (qL.Count > 0 && qR.Count > 0)
                        obs.OnNext(resultSelector(qL.Dequeue(), qR.Dequeue()));
                    if ((doneL && qL.Count == 0) || (doneR && qR.Count == 0))
                        Complete();
                }

                sub1 = _inner.Subscribe(new LambdaObserver<T>(
                    onNext:      v  => { lock (gate) { qL.Enqueue(v);  TryEmit(); } },
                    onError:     Fail,
                    onCompleted: () => { lock (gate) { doneL = true;   TryEmit(); } }));

                if (Volatile.Read(ref terminated) == 0)
                {
                    sub2 = ObsOf(other, _ct).Subscribe(new LambdaObserver<TOther>(
                        onNext:      v  => { lock (gate) { qR.Enqueue(v);  TryEmit(); } },
                        onError:     Fail,
                        onCompleted: () => { lock (gate) { doneR = true;   TryEmit(); } }));

                    if (Volatile.Read(ref terminated) != 0)
                    {
                        sub2.Dispose();
                        sub2 = null;
                    }
                }

                return new CompositeDisposable(sub1, sub2);
            }));

        public IReactiveEventStream<TInner> Switch<TInner>()
            => new DefaultReactiveEventStream<TInner>(
                FuncObservable<TInner>.Create(obs =>
                {
                    IDisposable? innerSub   = null;
                    var gate                = new object();
                    var outerDone           = false;
                    var innerDone           = true;
                    var terminated          = 0;

                    void DisposeInner()
                    {
                        IDisposable? current;
                        lock (gate)
                        {
                            current = innerSub;
                            innerSub = null;
                        }

                        current?.Dispose();
                    }

                    void Fail(Exception ex)
                    {
                        if (Interlocked.Exchange(ref terminated, 1) != 0)
                            return;

                        try
                        {
                            DisposeInner();
                        }
                        finally
                        {
                            obs.OnError(ex);
                        }
                    }

                    void Complete()
                    {
                        if (Interlocked.Exchange(ref terminated, 1) != 0)
                            return;

                        try
                        {
                            DisposeInner();
                        }
                        finally
                        {
                            obs.OnCompleted();
                        }
                    }

                    var outerSub = _inner.Subscribe(new LambdaObserver<T>(
                        onNext: item =>
                        {
                            if (Volatile.Read(ref terminated) != 0)
                                return;

                            if (item is not IReactiveEventStream<TInner> innerStream)
                                throw new InvalidCastException(
                                    $"Switch<{typeof(TInner).Name}>: stream element {typeof(T).Name} is not IReactiveEventStream<{typeof(TInner).Name}>.");

                            IDisposable? old;
                            lock (gate) { old = innerSub; innerDone = false; }
                            old?.Dispose();

                            lock (gate)
                            {
                                innerSub = ObsOf<TInner>(innerStream, _ct).Subscribe(new LambdaObserver<TInner>(
                                    onNext:  obs.OnNext,
                                    onError: Fail,
                                    onCompleted: () =>
                                    {
                                        lock (gate) innerDone = true;
                                        if (Volatile.Read(ref outerDone)) Complete();
                                    }));

                                if (Volatile.Read(ref terminated) != 0)
                                {
                                    innerSub.Dispose();
                                    innerSub = null;
                                }
                            }
                        },
                        onError:     Fail,
                        onCompleted: () =>
                        {
                            Volatile.Write(ref outerDone, true);
                            if (Volatile.Read(ref innerDone)) Complete();
                        }));

                    return new CompositeDisposable(outerSub, new ActionDisposable(() =>
                    {
                        DisposeInner();
                    }));
                }), _ct);

        // ── Error handling ────────────────────────────────────────────────────

        public IReactiveEventStream<T> Retry(int maxRetries, TimeSpan backoff)
            => Wrap(FuncObservable<T>.Create(obs =>
            {
                var cts     = CancellationTokenSource.CreateLinkedTokenSource(_ct);
                var attempt = 0;
                var gate    = new object();
                IDisposable? current = null;

                void Subscribe()
                {
                    current = _inner.Subscribe(new LambdaObserver<T>(
                        onNext:  obs.OnNext,
                        onError: ex =>
                        {
                            if (attempt >= maxRetries) { obs.OnError(ex); return; }
                            var delay = TimeSpan.FromMilliseconds(backoff.TotalMilliseconds * (attempt + 1));
                            attempt++;
                            _ = Task.Delay(delay, cts.Token).ContinueWith(
                                _ => { lock (gate) Subscribe(); },
                                CancellationToken.None,
                                TaskContinuationOptions.OnlyOnRanToCompletion,
                                TaskScheduler.Default);
                        },
                        onCompleted: obs.OnCompleted));
                }

                lock (gate) Subscribe();
                return new CompositeDisposable(new ActionDisposable(() => { lock (gate) current?.Dispose(); }), cts);
            }));

        public IReactiveEventStream<T> Catch(Func<Exception, IReactiveEventStream<T>> fallback)
            => Wrap(FuncObservable<T>.Create(obs =>
            {
                var gate = new object();
                IDisposable? fallbackSub = null;

                var outerSub = _inner.Subscribe(new LambdaObserver<T>(
                    onNext:  obs.OnNext,
                    onError: ex =>
                    {
                        try
                        {
                            var fb = fallback(ex);
                            var nextSub = ObsOf(fb, _ct).Subscribe(obs);
                            lock (gate)
                            {
                                fallbackSub?.Dispose();
                                fallbackSub = nextSub;
                            }
                        }
                        catch (Exception ex2) { obs.OnError(ex2); }
                    },
                    onCompleted: obs.OnCompleted));

                return new CompositeDisposable(
                    outerSub,
                    new ActionDisposable(() =>
                    {
                        lock (gate)
                        {
                            fallbackSub?.Dispose();
                            fallbackSub = null;
                        }
                    }));
            }));

        // ── Materialisation ───────────────────────────────────────────────────

        public IAsyncEnumerable<T> ToAsyncEnumerable(CancellationToken cancellationToken = default)
        {
            var ct = cancellationToken == default ? _ct : cancellationToken;
            return ReactiveStreamBridge.ToAsyncEnumerable(_inner, ct);
        }

        public ChannelReader<T> ToChannelReader(int capacity, CancellationToken cancellationToken = default)
        {
            var ct      = cancellationToken == default ? _ct : cancellationToken;
            var channel = Channel.CreateBounded<T>(new BoundedChannelOptions(capacity)
            {
                FullMode    = BoundedChannelFullMode.Wait,
                SingleReader = true
            });
            var observer = new ChannelObserver<T>(channel.Writer);
            var sub = _inner.Subscribe(observer);
            ct.Register(() =>
            {
                observer.Dispose();
                sub.Dispose();
                channel.Writer.TryComplete();
            });
            return channel.Reader;
        }

        // ── Builder helpers ───────────────────────────────────────────────────

        private DefaultReactiveEventStream<T>    Wrap    (IObservable<T>    obs) => new(obs, _ct);
        private DefaultReactiveEventStream<TOut> WrapOut<TOut>(IObservable<TOut> obs) => new(obs, _ct);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // RxConsumerAdapter<T> — surfaces an IReactiveEventStream as IEventConsumer
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Adapts an <see cref="IReactiveEventStream{T}"/> to the <see cref="IEventConsumer{T}"/> contract.
    /// Each item emitted by the pipeline is wrapped in a synthetic <see cref="ReceivedEvent{T}"/>.
    /// </summary>
    public sealed class RxConsumerAdapter<T> : IEventConsumer<T>
    {
        private readonly IReactiveEventStream<T> _pipeline;

        public RxConsumerAdapter(IReactiveEventStream<T> pipeline)
            => _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));

        public async IAsyncEnumerable<ReceivedEvent<T>> ConsumeAsync(
            string topic,
            ConsumerGroupPolicy groupPolicy,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await foreach (var item in _pipeline.ToAsyncEnumerable(cancellationToken).ConfigureAwait(false))
            {
                yield return new ReceivedEvent<T>
                {
                    Envelope = new EventEnvelope<T>
                    {
                        Payload   = item,
                        Topic     = topic,
                        EventType = typeof(T).FullName ?? typeof(T).Name
                    },
                    AckContext = NoOpAckContext.Instance,
                    Partition  = new PartitionAssignment { Topic = topic, PartitionId = 0, Offset = -1 }
                };
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Internal infrastructure — minimal observable primitives
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>Lightweight observable built from a factory delegate. Replaces Observable.Create from Rx.NET.</summary>
    internal sealed class FuncObservable<T> : IObservable<T>
    {
        private readonly Func<IObserver<T>, IDisposable> _subscribe;

        private FuncObservable(Func<IObserver<T>, IDisposable> subscribe) => _subscribe = subscribe;

        public IDisposable Subscribe(IObserver<T> observer) => _subscribe(observer);

        /// <summary>Creates an observable using a factory that returns an <see cref="IDisposable"/> teardown.</summary>
        public static FuncObservable<T> Create(Func<IObserver<T>, IDisposable> subscribe)
            => new(subscribe);

        /// <summary>Creates an observable using a factory that returns a <see cref="CancellationTokenSource"/> teardown.</summary>
        public static FuncObservable<T> Create(Func<IObserver<T>, CancellationTokenSource> subscribe)
            => new(obs =>
            {
                var cts = subscribe(obs);
                return new ActionDisposable(() =>
                {
                    try
                    {
                        cts.Cancel();
                    }
                    finally
                    {
                        cts.Dispose();
                    }
                });
            });
    }

    /// <summary>Observer built from three delegates.</summary>
    internal sealed class LambdaObserver<T> : IObserver<T>
    {
        private readonly Action<T>          _onNext;
        private readonly Action<Exception>? _onError;
        private readonly Action?            _onCompleted;
        private int _terminated;

        internal LambdaObserver(Action<T> onNext, Action<Exception>? onError = null, Action? onCompleted = null)
        {
            _onNext      = onNext;
            _onError     = onError;
            _onCompleted = onCompleted;
        }

        public void OnNext(T value)
        {
            if (Volatile.Read(ref _terminated) != 0)
                return;

            try
            {
                _onNext(value);
            }
            catch (Exception ex)
            {
                OnError(ex);
            }
        }

        public void OnError(Exception ex)
        {
            if (Interlocked.Exchange(ref _terminated, 1) != 0)
                return;

            _onError?.Invoke(ex);
        }

        public void OnCompleted()
        {
            if (Interlocked.Exchange(ref _terminated, 1) != 0)
                return;

            _onCompleted?.Invoke();
        }
    }

    /// <summary>Observer that forwards items directly into a <see cref="ChannelWriter{T}"/>.</summary>
    internal sealed class ChannelObserver<T> : IObserver<T>, IDisposable
    {
        private readonly ChannelWriter<T> _writer;
        private readonly ConcurrentQueue<T> _pending = new();
        private Exception? _completionError;
        private int _draining;
        private int _completionState;
        internal ChannelObserver(ChannelWriter<T> writer) => _writer = writer;

        public void OnNext(T value)
        {
            if (Volatile.Read(ref _completionState) != 0)
                return;

            _pending.Enqueue(value);
            EnsureDrain();
        }

        public void OnError(Exception ex)
        {
            _completionError = ex;
            Interlocked.Exchange(ref _completionState, 1);
            EnsureDrain();
        }

        public void OnCompleted()
        {
            Interlocked.Exchange(ref _completionState, 1);
            EnsureDrain();
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _completionState, 1);
            EnsureDrain();
        }

        private void EnsureDrain()
        {
            if (Interlocked.CompareExchange(ref _draining, 1, 0) != 0)
                return;

            _ = Task.Run(DrainAsync);
        }

        private async Task DrainAsync()
        {
            try
            {
                while (true)
                {
                    while (_pending.TryDequeue(out var value))
                        await _writer.WriteAsync(value).ConfigureAwait(false);

                    if (Volatile.Read(ref _completionState) != 0)
                    {
                        _writer.TryComplete(_completionError);
                        return;
                    }

                    Interlocked.Exchange(ref _draining, 0);

                    if (_pending.IsEmpty && Volatile.Read(ref _completionState) == 0)
                        return;

                    if (Interlocked.CompareExchange(ref _draining, 1, 0) != 0)
                        return;
                }
            }
            catch (ChannelClosedException)
            {
            }
            catch (Exception ex)
            {
                _writer.TryComplete(ex);
            }
        }
    }

    /// <summary>Disposes multiple <see cref="IDisposable"/> instances in sequence.</summary>
    internal sealed class CompositeDisposable : IDisposable
    {
        private readonly IDisposable[] _disposables;
        internal CompositeDisposable(params IDisposable?[] disposables) => _disposables = Array.FindAll(disposables, static d => d != null)!;

        public void Dispose()
        {
            foreach (var d in _disposables)
            {
                try
                {
                    if (d is CancellationTokenSource cts)
                    {
                        try { cts.Cancel(); } catch { /* best-effort */ }
                        cts.Dispose();
                    }
                    else
                    {
                        d.Dispose();
                    }
                }
                catch { /* best-effort */ }
            }
        }
    }

    /// <summary>Disposable backed by an action delegate.</summary>
    internal sealed class ActionDisposable : IDisposable
    {
        private Action? _action;
        internal ActionDisposable(Action action) => _action = action;
        public void Dispose() { Interlocked.Exchange(ref _action, null)?.Invoke(); }
    }
}
