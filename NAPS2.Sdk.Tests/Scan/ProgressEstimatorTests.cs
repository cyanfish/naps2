using NAPS2.Scan;
using NAPS2.Scan.Internal;
using Xunit;

namespace NAPS2.Sdk.Tests.Scan;

public class ProgressEstimatorTests
{
    private const int ESTIMATE_INTERVAL = 250;

    private readonly ProgressEstimator.TimingCache _timingCache = new();
    private readonly ProgressEstimator _estimator;
    private readonly List<double> _progress = [];
    private int _pageStarts;
    private long _now;
    private FakeTimer? _timer;

    public ProgressEstimatorTests()
    {
        _estimator = CreateEstimator(PaperSource.Flatbed);
    }

    private ProgressEstimator CreateEstimator(PaperSource paperSource)
    {
        var options = new ScanOptions
        {
            Device = new ScanDevice(Driver.Twain, "id", "name"),
            PaperSource = paperSource
        };
        var scanEvents = new ScanEvents(() => _pageStarts++, _progress.Add, (_, _) => { });
        return new ProgressEstimator(options, scanEvents, _timingCache, () => _now,
            tick => _timer = new FakeTimer(tick, _now + ESTIMATE_INTERVAL));
    }

    private ProgressEstimator.TimingInfo? CachedTiming =>
        _timingCache.Read(new ProgressEstimator.TimingKey("id", PaperSource.Flatbed, BitDepth.Color, 0, null));

    private void AdvanceTo(long time)
    {
        while (_timer is { IsDisposed: false } timer && timer.NextDue <= time)
        {
            _now = timer.NextDue;
            timer.NextDue += ESTIMATE_INTERVAL;
            timer.Tick();
        }
        _now = time;
    }

    private void ScanPage(long start, long end)
    {
        AdvanceTo(start);
        _estimator.MarkStart(0);
        AdvanceTo(end);
        _estimator.MarkCompletion();
    }

    [Fact]
    public void NoTimingInfo()
    {
        _estimator.MarkStart(0);
        AdvanceTo(5000);

        Assert.Equal(1, _pageStarts);
        Assert.Empty(_progress);
        Assert.Null(_timer);
    }

    [Fact]
    public void RecordsTotalTime()
    {
        ScanPage(1000, 5000);

        Assert.Equal(new ProgressEstimator.TimingInfo(0, 4000), CachedTiming);
    }

    [Fact]
    public void EstimatesFromPreviousTiming()
    {
        ScanPage(0, 4000);

        AdvanceTo(10000);
        _estimator.MarkStart(0);
        AdvanceTo(12000);

        Assert.Equal(2, _pageStarts);
        Assert.Equal([0.0625, 0.125, 0.1875, 0.25, 0.3125, 0.375, 0.4375, 0.5], _progress);
    }

    [Fact]
    public void EstimatesAreCapped()
    {
        ScanPage(0, 500);

        _estimator.MarkStart(0);
        AdvanceTo(1500);

        Assert.Equal([0.5, 1.0, 1.0, 1.0], _progress);
    }

    [Fact]
    public void TimingIsSeparatePerPaperSource()
    {
        ScanPage(0, 1000);

        var feederEstimator = CreateEstimator(PaperSource.Feeder);
        feederEstimator.MarkStart(0);
        AdvanceTo(5000);

        Assert.Empty(_progress);
    }

    [Fact]
    public void TransferProgressStopsEstimates()
    {
        ScanPage(0, 4000);

        _estimator.MarkStart(1000);
        AdvanceTo(4400);
        _estimator.MarkProgress(100, 1000);
        AdvanceTo(10000);

        Assert.Equal([0.0625, 0.1], _progress);
        Assert.True(_timer!.IsDisposed);
    }

    [Fact]
    public void RecordsOverheadFromTransferProgress()
    {
        _estimator.MarkStart(1000);
        AdvanceTo(1000);
        _estimator.MarkProgress(100, 1000);
        AdvanceTo(1900);
        _estimator.MarkProgress(1000, 1000);
        _estimator.MarkCompletion();

        Assert.Equal([0.1, 1.0], _progress);
        Assert.Equal(new ProgressEstimator.TimingInfo(900, 1900), CachedTiming);
    }

    [Fact]
    public void NativeTransferRecordsTotalTime()
    {
        _estimator.MarkStart(1000);
        AdvanceTo(2000);
        _estimator.MarkCompletion();

        Assert.Equal(new ProgressEstimator.TimingInfo(0, 2000), CachedTiming);
    }

    [Fact]
    public void TransferProgressWithOverhead()
    {
        _estimator.MarkStart(1000);
        AdvanceTo(1000);
        _estimator.MarkProgress(500, 1000);
        AdvanceTo(1500);
        _estimator.MarkProgress(1000, 1000);
        _estimator.MarkCompletion();
        Assert.Equal(new ProgressEstimator.TimingInfo(500, 1500), CachedTiming);
        _progress.Clear();

        _estimator.MarkStart(1000);
        _estimator.MarkProgress(500, 1000);

        Assert.Equal(2 / 3.0, _progress.Single(), 1e-9);
    }

    [Fact]
    public void CompletionStopsEstimates()
    {
        ScanPage(0, 1000);
        ScanPage(1000, 1500);
        _progress.Clear();

        AdvanceTo(5000);

        Assert.True(_timer!.IsDisposed);
        Assert.Empty(_progress);
    }

    [Fact]
    public void DisposeStopsEstimates()
    {
        ScanPage(0, 1000);
        _estimator.MarkStart(0);

        _estimator.Dispose();

        Assert.True(_timer!.IsDisposed);
    }

    [Fact]
    public void ThrowsIfNotStarted()
    {
        Assert.Throws<InvalidOperationException>(() => _estimator.MarkProgress(1, 2));
        Assert.Throws<InvalidOperationException>(() => _estimator.MarkCompletion());
    }

    private class FakeTimer(Action tick, long firstDue) : IDisposable
    {
        public long NextDue { get; set; } = firstDue;

        public bool IsDisposed { get; private set; }

        public void Tick() => tick();

        public void Dispose() => IsDisposed = true;
    }
}
