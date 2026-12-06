using System.Threading;

namespace NAPS2.Scan.Internal;

/// <summary>
/// For drivers that don't provide real progress data, this class maintains a static cache of past scan timing to
/// estimate how long future page scans will take in order to give a useful progress bar.
///
/// If the driver reports how much of the page has been transferred (e.g. pixels for Twain memory buffer scans), that is
/// incorporated into the calculations.
///
/// The mathematical model used is that there is some fixed overhead time at the start of the scan, then a fixed rate
/// to transfer all the data.
/// </summary>
internal class ProgressEstimator : IDisposable
{
    private const int ESTIMATE_INTERVAL = 250;

    private readonly IScanEvents _scanEvents;
    private readonly TimingCache _timingCache;
    private readonly TimingKey _key;

    private long _timeToFirstTransfer;
    private long _transferredAtFirstTransfer;
    private long _total;
    private TimingInfo? _previousTimingInfo;
    private readonly Func<long> _clock;
    private readonly Func<Action, IDisposable> _startTimer;
    private long? _startTime;
    private IDisposable? _timer;

    public static bool SupportsDriver(Driver driver)
    {
        return driver is Driver.Twain or Driver.Escl;
    }

    public static bool HasTimingInfo(ScanOptions options)
    {
        return TimingCache.Instance.Read(GetTimingKey(options)) != null;
    }

    private static TimingKey GetTimingKey(ScanOptions options)
    {
        return new TimingKey(options.Device?.ID, options.PaperSource, options.BitDepth, options.Dpi,
            options.PageSize);
    }

    public ProgressEstimator(ScanOptions options, IScanEvents scanEvents)
        : this(options, scanEvents, TimingCache.Instance)
    {
    }

    public ProgressEstimator(ScanOptions options, IScanEvents scanEvents, TimingCache timingCache)
        : this(options, scanEvents, timingCache, null, null)
    {
    }

    internal ProgressEstimator(ScanOptions options, IScanEvents scanEvents, TimingCache timingCache,
        Func<long>? clock, Func<Action, IDisposable>? startTimer)
    {
        var stopwatch = Stopwatch.StartNew();
        _clock = clock ?? (() => stopwatch.ElapsedMilliseconds);
        _startTimer = startTimer ??
                      (tick => new Timer(_ => tick(), null, ESTIMATE_INTERVAL, ESTIMATE_INTERVAL));
        _scanEvents = scanEvents;
        _timingCache = timingCache;
        _key = GetTimingKey(options);
    }

    private long ElapsedMilliseconds => _clock() - _startTime!.Value;

    /// <summary>
    /// Marks the start of a page. If the driver reports transfer progress, the total amount (e.g. pixels) should be
    /// specified, otherwise 0.
    /// </summary>
    public void MarkStart(long total)
    {
        lock (this)
        {
            _startTime = _clock();
            _timeToFirstTransfer = -1;
            _transferredAtFirstTransfer = -1;
            _total = total;
            _scanEvents.PageStart();

            StopTimer();
            _previousTimingInfo = _timingCache.Read(_key);
            if (_previousTimingInfo != null)
            {
                _timer = _startTimer(SendEstimatedProgress);
            }
        }
    }

    private void SendEstimatedProgress()
    {
        lock (this)
        {
            if (_timeToFirstTransfer == -1 && _timer != null && _previousTimingInfo != null)
            {
                _scanEvents.PageProgress(Math.Min(1,
                    ElapsedMilliseconds / (double) _previousTimingInfo.TotalMillis));
            }
        }
    }

    public void MarkCompletion()
    {
        lock (this)
        {
            if (_startTime == null)
            {
                throw new InvalidOperationException();
            }
            StopTimer();
            if (_total <= 0 || _transferredAtFirstTransfer == _total)
            {
                _timingCache.Add(_key, new TimingInfo(0, ElapsedMilliseconds));
                return;
            }
            var totalTime = ElapsedMilliseconds;
            var timeSinceFirstTransfer = totalTime - _timeToFirstTransfer;
            var transferredSinceFirstTransfer = _total - _transferredAtFirstTransfer;
            var transferRate = transferredSinceFirstTransfer / (double) timeSinceFirstTransfer;
            var overheadOffset = (int) (_transferredAtFirstTransfer / transferRate);
            var overhead = Math.Max(0, _timeToFirstTransfer - overheadOffset);
            _timingCache.Add(_key, new TimingInfo(overhead, totalTime));
        }
    }

    public void MarkProgress(long transferred, long total)
    {
        lock (this)
        {
            if (_startTime == null)
            {
                throw new InvalidOperationException();
            }
            if (_timeToFirstTransfer == -1)
            {
                _timeToFirstTransfer = ElapsedMilliseconds;
                _transferredAtFirstTransfer = transferred;
                StopTimer();
            }
            var progress = transferred / (double) total;
            if (_previousTimingInfo != null && _previousTimingInfo.TotalMillis > 0)
            {
                var overheadDone = _previousTimingInfo.OverheadMillis / (double) _previousTimingInfo.TotalMillis;
                var nonOverheadRatio = (_previousTimingInfo.TotalMillis - _previousTimingInfo.OverheadMillis) /
                                       (double) _previousTimingInfo.TotalMillis;
                progress = overheadDone + progress * nonOverheadRatio;
            }
            _scanEvents.PageProgress(progress);
        }
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose()
    {
        lock (this)
        {
            StopTimer();
        }
    }

    public class TimingCache
    {
        public static TimingCache Instance = new();

        public void Add(TimingKey key, TimingInfo value)
        {
            lock (_cache)
            {
                _cache[key] = value;
            }
        }

        public TimingInfo? Read(TimingKey key)
        {
            lock (_cache)
            {
                return _cache.Get(key);
            }
        }

        private readonly Dictionary<TimingKey, TimingInfo> _cache = new();
    }

    public record TimingKey(
        string? DeviceId, PaperSource PaperSource, BitDepth BitDepth, int Dpi, PageSize? PageSize);

    public record TimingInfo(long OverheadMillis, long TotalMillis);
}
