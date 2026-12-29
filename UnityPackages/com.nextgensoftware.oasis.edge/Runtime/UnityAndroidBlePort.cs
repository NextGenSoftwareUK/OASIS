#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Edge.NearbySync;
using UnityEngine;
using UnityEngine.Scripting;

namespace NextGenSoftware.OASIS.Edge.Unity
{
    /// <summary>Create and dispose on the Unity thread after the player grants Bluetooth permissions.</summary>
    [Preserve]
    public sealed class UnityAndroidBlePort : AndroidJavaProxy, IBleGattPort, IDisposable
    {
        private const string Native = "one.oasisomniverse.edge.EdgeBlePort";
        private readonly SynchronizationContext _unity;
        private readonly ConcurrentDictionary<string, byte> _peers = new ConcurrentDictionary<string, byte>();
        private readonly ConcurrentDictionary<int, TaskCompletionSource<bool>> _pending =
            new ConcurrentDictionary<int, TaskCompletionSource<bool>>();
        private AndroidJavaObject _radio;
        private volatile bool _closed;
        private int _sequence;

        public int NegotiatedMtu => BleGattProfile.DefaultMtu;
        public IReadOnlyCollection<string> ConnectedDeviceIds => _peers.Keys.ToArray();
        public event Action<string, byte[]> ValueReceived;
        public event Action<int> RadioFailed;

        public UnityAndroidBlePort(bool host) : base(Native + "$Events")
        {
            _unity = SynchronizationContext.Current ?? throw new InvalidOperationException("Start Bluetooth on the Unity thread.");
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            _radio = new AndroidJavaObject(Native, activity, this);
            try { _radio.Call("start", host); }
            catch { Dispose(); throw; }
        }

        [Preserve] public void peer(string id, bool ready)
        {
            if (_closed) return;
            if (ready) _peers[id] = 0;
            else _peers.TryRemove(id, out _);
        }

        [Preserve] public void frame(string id, string bytes)
        {
            if (!_closed && _peers.ContainsKey(id)) ValueReceived?.Invoke(id, Convert.FromBase64String(bytes));
        }

        [Preserve] public void sent(int ticket, bool success)
        {
            if (_pending.TryGetValue(ticket, out var waiter)) waiter.TrySetResult(success);
        }

        [Preserve] public void failed(int code) => _unity.Post(_ =>
        {
            if (_closed) return;
            Dispose();
            RadioFailed?.Invoke(code);
        }, null);

        public async Task WriteAsync(string id, byte[] value, CancellationToken cancellationToken)
        {
            if (_closed || !_peers.ContainsKey(id)) throw new InvalidOperationException("Nearby device unavailable.");
            var ticket = Interlocked.Increment(ref _sequence);
            var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stop.CancelAfter(TimeSpan.FromSeconds(10));
            using var registration = stop.Token.Register(() => waiter.TrySetCanceled());
            _pending[ticket] = waiter;
            try
            {
                _unity.Post(_ =>
                {
                    if (_closed || waiter.Task.IsCompleted) { waiter.TrySetCanceled(); return; }
                    try
                    {
                        if (!_radio.Call<bool>("send", id, Convert.ToBase64String(value), ticket))
                            waiter.TrySetResult(false);
                    }
                    catch (Exception error) { waiter.TrySetException(error); }
                }, null);
                if (!await waiter.Task.ConfigureAwait(false))
                    throw new InvalidOperationException("Bluetooth write failed.");
            }
            finally { _pending.TryRemove(ticket, out _); }
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            foreach (var waiter in _pending.Values) waiter.TrySetCanceled();
            _peers.Clear();
            try { _radio.Call("close"); }
            finally { _radio.Dispose(); }
        }
    }
}
#endif
