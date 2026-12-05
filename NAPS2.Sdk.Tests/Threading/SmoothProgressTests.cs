using Xunit;

namespace NAPS2.Sdk.Tests.Threading;

public class SmoothProgressTests
{
    private const int TIMER_INTERVAL = 16;

    private readonly SmoothProgress _progress;
    private readonly List<double> _outputs = [];
    private long _now;
    private FakeTimer? _timer;

    public SmoothProgressTests()
    {
        _progress = new SmoothProgress(() => _now, StartTimer);
        _progress.OutputProgressChanged += (_, args) => _outputs.Add(args.Value);
    }

    private double Output => _outputs.LastOrDefault();

    private IDisposable StartTimer(Action tick)
    {
        _timer = new FakeTimer(tick, _now);
        return _timer;
    }

    private void AdvanceTo(long time)
    {
        while (_timer is { IsDisposed: false } timer && timer.NextDue <= time)
        {
            _now = timer.NextDue;
            timer.NextDue += TIMER_INTERVAL;
            timer.Tick();
        }
        _now = time;
    }

    private void Input(long time, double value)
    {
        AdvanceTo(time);
        _progress.InputProgressChanged(value);
    }

    [Fact]
    public void NoInput()
    {
        AdvanceTo(5000);

        Assert.Equal(0, Output);
        Assert.Null(_timer);
    }

    [Fact]
    public void SteadyInputTracksInput()
    {
        for (int i = 1; i <= 9; i++)
        {
            Input(i * 1000, i / 10.0);
            AdvanceTo(i * 1000 + 999);
            Assert.InRange(Output, i / 10.0 - 0.05, (i + 1) / 10.0);
        }
    }

    [Fact]
    public void CompletesWhenInputReachesOne()
    {
        Input(1000, 0.3);
        AdvanceTo(1500);
        Assert.InRange(Output, 0.01, 0.99);

        Input(1500, 1.0);
        AdvanceTo(1500 + TIMER_INTERVAL);
        Assert.InRange(Output, 0.01, 0.99);

        AdvanceTo(1500 + 150 + TIMER_INTERVAL);
        Assert.Equal(1.0, Output);
    }

    [Fact]
    public void FastProgressDoesNotSlowDownOnCompletion()
    {
        for (int i = 1; i <= 9; i++)
        {
            Input(i * 100, i / 10.0);
        }
        Input(1000, 1.0);
        AdvanceTo(1100);

        Assert.Equal(1.0, Output);
    }

    [Fact]
    public void OutputIsMonotonicAndBounded()
    {
        Input(100, 0.05);
        Input(100, 0.1);
        Input(101, 0.3);
        Input(500, 0.2);
        Input(2000, 0.6);
        Input(2000, 0.4);
        Input(6000, 0.7);
        Input(6100, 0.99);
        AdvanceTo(10000);

        Assert.All(_outputs, x => Assert.InRange(x, 0, 1));
        for (int i = 1; i < _outputs.Count; i++)
        {
            Assert.True(_outputs[i] >= _outputs[i - 1], $"Output decreased at {i}: {_outputs[i - 1]} -> {_outputs[i]}");
        }
    }

    [Fact]
    public void ResetReturnsToZeroAndStopsTimer()
    {
        Input(1000, 0.2);
        Input(2000, 0.4);
        AdvanceTo(2500);
        Assert.True(Output > 0);

        _progress.Reset();
        Assert.Equal(0, Output);
        Assert.True(_timer!.IsDisposed);

        AdvanceTo(5000);
        Assert.Equal(0, Output);
    }

    [Fact]
    public void ResetDoesNotCarryOverVelocity()
    {
        Input(50, 0.5);
        Input(100, 0.9);
        AdvanceTo(1000);
        _progress.Reset();

        Input(2000, 0.1);
        AdvanceTo(2999);

        Assert.InRange(Output, 0.05, 0.15);
    }

    [Fact]
    public void DisposeStopsTimer()
    {
        Input(1000, 0.2);

        _progress.Dispose();

        Assert.True(_timer!.IsDisposed);
    }

    // https://github.com/cyanfish/naps2/issues/645
    [Fact]
    public void InputStallsAfterFastStart()
    {
        Input(200, 0.1);
        Input(400, 0.2);
        AdvanceTo(4900);

        Assert.True(Output < 0.5, $"Output {Output} ran ahead of stalled input 0.2");
    }

    [Fact]
    public void InputStallsNearEnd()
    {
        for (int i = 1; i <= 9; i++)
        {
            Input(i * 100, i / 10.0);
        }
        AdvanceTo(10000);

        Assert.InRange(Output, 0.9, 0.95);
    }

    private class FakeTimer(Action tick, long startTime) : IDisposable
    {
        public long NextDue { get; set; } = startTime;

        public bool IsDisposed { get; private set; }

        public void Tick() => tick();

        public void Dispose() => IsDisposed = true;
    }
}
