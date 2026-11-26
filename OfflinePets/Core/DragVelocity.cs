using System;
using System.Collections.Generic;
using System.Windows;

namespace OfflinePets.Core;

// Release sampling follows OpenPets pet-throw-core.ts (see OpenPets-LICENSE.txt).
internal sealed class DragVelocity
{
    private readonly Queue<(double Time, Point Position)> _samples = new();
    private Point? _last;

    public void Begin(double time, Point position)
    {
        _samples.Clear();
        _last = null;
        Sample(time, position);
    }

    public void Sample(double time, Point position)
    {
        if (_last == position) return;
        _last = position;
        while (_samples.Count > 0 && _samples.Peek().Time < time - 100) _samples.Dequeue();
        _samples.Enqueue((time, position));
        _lastTime = time;
    }

    private double _lastTime;
    public Vector Release(double time, double scale)
    {
        if (_samples.Count < 2 || time - _lastTime > 80) return default;
        var first = _samples.Peek();
        double dt = (_lastTime - first.Time) / 1000;
        if (dt <= 0) return default;
        Vector velocity = (_last!.Value - first.Position) / dt;
        if (velocity.Length < 400 * scale) return default;
        return velocity * Math.Min(1, 6000 * scale / velocity.Length);
    }
}
