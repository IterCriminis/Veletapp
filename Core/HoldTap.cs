using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Veletapp.Core;

/// <summary>Tells a tap from a long press, for keys and buttons with a job for each. Those with a
/// single job act the moment they go down. What it runs is run in order, away from the caller.</summary>
internal sealed class HoldTap
{
    private sealed class Held { public KeyAction Action = null!; public Timer? Timer; public bool Long; }
    private readonly Action<KeyAction, bool> _run; private readonly int _ms; private readonly Dictionary<int, Held> _down = new(); private Task _tail = Task.CompletedTask;

    public HoldTap(Action<KeyAction, bool> run, int ms = 500) { _run = run; _ms = ms; }

    public void Down(int id, KeyAction a)
    {
        lock (_down)
        {
            if (_down.ContainsKey(id)) return;
            var h = _down[id] = new Held { Action = a };
            if (a.Hold is null) Queue(a, true);
            else h.Timer = new Timer(_ => { lock (_down) { if (!_down.TryGetValue(id, out var now) || now != h || h.Long) return; h.Long = true; Queue(a.Hold, true); } }, null, _ms, Timeout.Infinite);
        }
    }

    public void Up(int id)
    {
        lock (_down)
        {
            if (!_down.Remove(id, out var h)) return; h.Timer?.Dispose();
            if (h.Action.Hold is null) Queue(h.Action, false);
            else if (h.Long) Queue(h.Action.Hold, false);
            else { Queue(h.Action, true); Queue(h.Action, false); }
        }
    }

    /// <summary>The keyboard has gone: nothing half pressed may go off later.</summary>
    public void Forget()
    {
        lock (_down) { foreach (var h in _down.Values) { h.Timer?.Dispose(); if (h.Action.Hold is null) Queue(h.Action, false); else if (h.Long) Queue(h.Action.Hold, false); } _down.Clear(); }
    }

    private void Queue(KeyAction a, bool down) => _tail = _tail.ContinueWith(_ => { try { _run(a, down); } catch (Exception ex) { Log.Write("[Acción] " + ex.Message); } }, TaskScheduler.Default);
}
