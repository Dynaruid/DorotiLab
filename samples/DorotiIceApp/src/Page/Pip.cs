using Doroti.Framework.Foundation;
using Doroti.Framework.Scheduler;
using Doroti.Runtime;
using Doroti.Ui;

namespace DorotiIceApp;

internal sealed class Pip : ChangeNotifier
{
    private readonly Ticker _ticker;
    private double _start, _last, _from;
    private bool _stream, _reduced, _surprised;
    private Doroti.Runtime.Timer? _reset;

    public Pip() => _ticker = new Ticker(Tick);
    public double Puff { get; private set; }
    public double Flow { get; private set; }
    public Offset Look { get; private set; } = Offset.zero;

    public void Watch(Offset point, double width, double height)
    {
        if (_reduced) return;
        Look = new Offset(Math.Clamp((point.dx / width - .5) * 3, -1, 1),
            Math.Clamp((point.dy / height - .525) * 3, -1, 1));
        notifyListeners();
    }

    public void Startle()
    {
        _reset?.cancel();
        _reset = new Doroti.Runtime.Timer(Duration.Create(milliseconds: 1550), () =>
        {
            _surprised = false;
            Animate();
        });
        _surprised = true;
        Animate();
    }

    public void Configure(bool stream, bool reduced)
    {
        if (_stream == stream && _reduced == reduced) return;
        _stream = stream;
        _reduced = reduced;
        Animate();
    }

    private void Animate()
    {
        _from = Puff;
        _start = _last;
        if (_reduced)
        {
            _ticker.stop();
            Puff = _surprised ? 1 : 0;
            notifyListeners();
        }
        else if (!_ticker.isActive && (_stream || _surprised || Puff > 0))
        {
            _last = _start = 0;
            _ticker.start();
        }
    }

    private void Tick(Duration elapsed)
    {
        double t = elapsed.inMicroseconds / 1e6;
        if (_stream) Flow = (Flow + (t - _last) / 8) % 1;
        _last = t;
        double k = Math.Clamp((t - _start) / (_surprised ? .22 : .52), 0, 1);
        Puff = _surprised ? 1 - (1 - _from) * Math.Pow(1 - k, 3) : _from * Math.Pow(1 - k, 2);
        notifyListeners();
        if (!_stream && k >= 1) _ticker.stop();
    }

    public override void dispose()
    {
        _reset?.cancel();
        _ticker.dispose();
        base.dispose();
    }
}
