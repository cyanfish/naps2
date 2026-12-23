using System.Threading;

namespace NAPS2.Threading;

public class SmoothProgress : IDisposable
{
    private const int INTERVAL = 16;
    private const int VELOCITY_SAMPLE_SIZE = 5;
    private const int COMPLETION_TIME = 150;

    private double _inputPos;
    private double _outputPos;

    private double _outputCeiling;
    private double _inputVelocity;
    private double _timeToCompletion;
    private double _outputVelocity;
    private long _outputLastUpdated;

    private readonly Func<long> _clock;
    private readonly Func<Action, IDisposable> _startTimer;
    private long _startTime;
    private IDisposable? _timer;

    private LinkedList<double> _previousInputPos = null!;
    private LinkedList<long> _previousInputTimes = null!;

    public SmoothProgress() : this(null, null)
    {
    }

    internal SmoothProgress(Func<long>? clock, Func<Action, IDisposable>? startTimer)
    {
        var stopwatch = Stopwatch.StartNew();
        _clock = clock ?? (() => stopwatch.ElapsedMilliseconds);
        _startTimer = startTimer ?? (tick => new Timer(_ => tick(), null, 0, INTERVAL));
        Reset();
    }

    private long ElapsedMilliseconds => _clock() - _startTime;

    public void Reset()
    {
        lock (this)
        {
            _inputPos = 0;
            _outputPos = 0;
            _outputCeiling = 0;
            _inputVelocity = 0;
            _timeToCompletion = 0;
            _outputVelocity = 0;
            InvokeOutputProgressChanged();

            _timer?.Dispose();
            _timer = null;

            _startTime = _clock();

            _previousInputPos = [];
            _previousInputPos.AddLast(0);
            _previousInputTimes = [];
            _previousInputTimes.AddLast(0);
        }
    }

    public void InputProgressChanged(double value)
    {
        lock (this)
        {
            if (_inputPos < value)
            {
                _inputPos = value;
                _previousInputPos.AddLast(_inputPos);
                _previousInputTimes.AddLast(ElapsedMilliseconds);

                var deltaPos = _previousInputPos.Last!.Value - SampleStart(_previousInputPos);
                var deltaTime = _previousInputTimes.Last!.Value - SampleStart(_previousInputTimes);

                // The output can lead the input by up to the average input step, but at most half the remaining progress
                var averageStep = deltaPos / (_previousInputPos.Count - 1);
                _outputCeiling = Math.Min(_inputPos + averageStep, (1 + _inputPos) / 2);

                if (deltaTime > 0 && _inputPos < 1)
                {
                    _inputVelocity = deltaPos / deltaTime;
                    _timeToCompletion = (1 - _inputPos) / _inputVelocity;
                    _outputVelocity = (1 - _outputPos) / _timeToCompletion;
                }

                if (_inputPos >= 1)
                {
                    _inputVelocity = 0;
                    _timeToCompletion = 0;
                    _outputVelocity = Math.Max(_outputVelocity, (1 - _outputPos) / COMPLETION_TIME);
                }

                if (_timer == null)
                {
                    _outputLastUpdated = ElapsedMilliseconds;
                    _timer = _startTimer(TimerTick);
                }
            }
        }
    }

    private T SampleStart<T>(LinkedList<T> list)
    {
        var node = list.Last!;
        for (int i = 0; i < VELOCITY_SAMPLE_SIZE; i++)
        {
            if (node.Previous == null)
            {
                break;
            }

            node = node.Previous;
        }
        if (node.Previous != null)
        {
            list.RemoveFirst();
        }
        return node.Value;
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }

    private void TimerTick()
    {
        lock (this)
        {
            var previousUpdateTime = _outputLastUpdated;
            _outputLastUpdated = ElapsedMilliseconds;
            var interval = _outputLastUpdated - previousUpdateTime;
            if (interval <= 0)
            {
                interval = INTERVAL;
            }
            // Slow down in the second half of the lead (approaching the ceiling) so that it doesn't run ahead if the input stalls
            var lead = _outputCeiling - _inputPos;
            var slowdown = _inputPos >= 1 ? 1 : lead > 0 ? Math.Max(0, Math.Min(1, 2 * (_outputCeiling - _outputPos) / lead)) : 0;
            _outputPos = Math.Min(1.0, _outputPos + _outputVelocity * interval * slowdown);
        }
        InvokeOutputProgressChanged();
    }

    private void InvokeOutputProgressChanged()
    {
        OutputProgressChanged?.Invoke(this, new ProgressChangeEventArgs(_outputPos));
    }

    public event ProgressChangeEventHandle? OutputProgressChanged;

    public delegate void ProgressChangeEventHandle(object sender, ProgressChangeEventArgs args);

    public class ProgressChangeEventArgs : EventArgs
    {
        public ProgressChangeEventArgs(double value)
        {
            Value = value;
        }

        public double Value { get; set; }
    }
}