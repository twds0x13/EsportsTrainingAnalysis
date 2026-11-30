using System;
using System.Collections.Generic;
using EsportsTraining.Client.Networking;

namespace EsportsTraining.Client.Session
{
    public enum ConnectivityState
    {
        Connected = 1,
        Disconnected = 2
    }

    public sealed class ConnectivityLogTracker
    {
        private readonly List<ConnectivityLogEventRequest> _events = new List<ConnectivityLogEventRequest>();
        private ConnectivityState? _lastState;

        public IReadOnlyList<ConnectivityLogEventRequest> Events { get { return _events; } }

        public void Observe(ConnectivityState state, long elapsedSinceSessionStartMs, DateTimeOffset observedAtUtc)
        {
            if (_lastState == state) return;
            _events.Add(new ConnectivityLogEventRequest
            {
                EventId = Guid.NewGuid(),
                Sequence = _events.Count,
                State = (int)state,
                ElapsedSinceSessionStartMs = elapsedSinceSessionStartMs,
                ObservedAtUtc = observedAtUtc.ToUniversalTime()
            });
            _lastState = state;
        }
    }
}
