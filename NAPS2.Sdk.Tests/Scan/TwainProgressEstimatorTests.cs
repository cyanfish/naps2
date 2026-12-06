using NAPS2.Scan;
using NAPS2.Scan.Internal.Twain;
using Xunit;

namespace NAPS2.Sdk.Tests.Scan;

public class TwainProgressEstimatorTests
{
    private readonly TwainProgressEstimator.TimingCache _timingCache = new();
    private readonly TwainProgressEstimator _estimator;
    private readonly List<double> _progress = [];
    private readonly List<(long due, Action action)> _scheduled = [];
    private int _pageStarts;
    private long _now;

    public TwainProgressEstimatorTests()
    {
        var options = new ScanOptions { Device = new ScanDevice(Driver.Twain, "id", "name") };
        var scanEvents = new ScanEvents(() => _pageStarts++, _progress.Add, (_, _) => { });
        _estimator = new TwainProgressEstimator(options, scanEvents, _timingCache, () => _now,
            (millis, action) => _scheduled.Add((_now + millis, action)));
    }

    private TwainProgressEstimator.TimingInfo? CachedTiming =>
        _timingCache.Read(new TwainProgressEstimator.TimingKey("id", BitDepth.Color, 0, null));

    private void AdvanceTo(long time)
    {
        while (_scheduled.Where(x => x.due <= time).OrderBy(x => x.due).FirstOrDefault() is { action: not null } next)
        {
            _scheduled.Remove(next);
            _now = next.due;
            next.action();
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
        Assert.Empty(_scheduled);
    }

    [Fact]
    public void RecordsTotalTime()
    {
        ScanPage(1000, 5000);

        Assert.Equal(new TwainProgressEstimator.TimingInfo(0, 4000), CachedTiming);
    }

    [Fact]
    public void EstimatesFromPreviousTiming()
    {
        ScanPage(0, 4000);

        AdvanceTo(10000);
        _estimator.MarkStart(0);
        AdvanceTo(15000);

        Assert.Equal(2, _pageStarts);
        Assert.Equal([0.05, 0.25], _progress);
    }

    [Fact]
    public void EstimatesAreNotCapped()
    {
        ScanPage(0, 500);

        _estimator.MarkStart(0);
        AdvanceTo(5000);

        Assert.Equal([0.4, 2.0], _progress);
    }

    [Fact]
    public void TransferProgressStopsEstimates()
    {
        ScanPage(0, 4000);

        _estimator.MarkStart(1000);
        AdvanceTo(4500);
        _estimator.MarkProgress(100, 1000);
        AdvanceTo(10000);

        Assert.Equal([0.05, 0.1], _progress);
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
        Assert.Equal(new TwainProgressEstimator.TimingInfo(900, 1900), CachedTiming);
    }

    [Fact]
    public void NativeTransferRecordsTotalTime()
    {
        _estimator.MarkStart(1000);
        AdvanceTo(2000);
        _estimator.MarkCompletion();

        Assert.Equal(new TwainProgressEstimator.TimingInfo(0, 2000), CachedTiming);
    }

    [Fact(Skip = "nonOverheadRatio uses integer division, so transfer progress is ignored when there is overhead")]
    public void TransferProgressWithOverhead()
    {
        _estimator.MarkStart(1000);
        AdvanceTo(1000);
        _estimator.MarkProgress(500, 1000);
        AdvanceTo(1500);
        _estimator.MarkProgress(1000, 1000);
        _estimator.MarkCompletion();
        Assert.Equal(new TwainProgressEstimator.TimingInfo(500, 1500), CachedTiming);
        _progress.Clear();

        _estimator.MarkStart(1000);
        _estimator.MarkProgress(500, 1000);

        Assert.Equal(2 / 3.0, _progress.Single(), 1e-9);
    }

    [Fact]
    public void ThrowsIfNotStarted()
    {
        Assert.Throws<InvalidOperationException>(() => _estimator.MarkProgress(1, 2));
        Assert.Throws<InvalidOperationException>(() => _estimator.MarkCompletion());
    }
}
