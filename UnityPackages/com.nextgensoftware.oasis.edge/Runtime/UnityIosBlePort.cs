#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Edge.NearbySync;

namespace NextGenSoftware.OASIS.Edge.Unity
{
    /// <summary>One foreground Core Bluetooth session. Create and dispose on the Unity thread.</summary>
    public sealed class UnityIosBlePort : IBleGattPort, IDisposable
    {
        private delegate void Callback(int kind, IntPtr peer, IntPtr bytes, int length, int ticket);
        [DllImport("__Internal")] private static extern int OASISEdgeBleStart(int host, Callback callback);
        [DllImport("__Internal")] private static extern int OASISEdgeBleWrite(string peer, byte[] bytes, int length, int ticket);
        [DllImport("__Internal")] private static extern void OASISEdgeBleStop();
        private static readonly Callback Receive = Dispatch;
        private static UnityIosBlePort _active;
        private readonly SynchronizationContext _unity;
        private readonly ConcurrentDictionary<string, byte> _peers = new ConcurrentDictionary<string, byte>();
        private readonly ConcurrentDictionary<int, TaskCompletionSource<bool>> _pending =
            new ConcurrentDictionary<int, TaskCompletionSource<bool>>();
        private int _sequence;
        private volatile bool _closed;

        public int NegotiatedMtu => BleGattProfile.DefaultMtu;
        public IReadOnlyCollection<string> ConnectedDeviceIds => _peers.Keys.ToArray();
        public event Action<string, byte[]> ValueReceived;
        public event Action<int> RadioFailed;

        public UnityIosBlePort(bool host)
        {
            _unity = SynchronizationContext.Current ?? throw new InvalidOperationException("Start Bluetooth on the Unity thread.");
            if (_active != null || OASISEdgeBleStart(host ? 1 : 0, Receive) == 0)
                throw new InvalidOperationException("Check the active radio and Bluetooth usage description.");
            _active = this;
        }

        [AOT.MonoPInvokeCallback(typeof(Callback))]
        private static void Dispatch(int kind, IntPtr peer, IntPtr bytes, int length, int ticket)
        {
            var port = _active;
            if (port == null || port._closed) return;
            try
            {
                if (kind == 5)
                {
                    port.Dispose();
                    port.RadioFailed?.Invoke(ticket);
                    return;
                }
                if (kind == 3 || kind == 4)
                {
                    if (port._pending.TryGetValue(ticket, out var waiter)) waiter.TrySetResult(kind == 3);
                    return;
                }
                if (peer == IntPtr.Zero) return;
                string id = Marshal.PtrToStringAnsi(peer);
                if (kind == 0) port._peers.TryRemove(id, out _);
                else if (kind == 1) port._peers[id] = 0;
                else if (kind == 2 && bytes != IntPtr.Zero && length > 0 && length <= 512 && port._peers.ContainsKey(id))
                {
                    var frame = new byte[length];
                    Marshal.Copy(bytes, frame, 0, length);
                    port.ValueReceived?.Invoke(id, frame);
                }
            }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        public async Task WriteAsync(string id, byte[] value, CancellationToken cancellationToken)
        {
            if (_closed || !_peers.ContainsKey(id)) throw new InvalidOperationException("Nearby device unavailable.");
            int ticket = Interlocked.Increment(ref _sequence);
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
                    if (OASISEdgeBleWrite(id, value, value.Length, ticket) == 0) waiter.TrySetResult(false);
                }, null);
                if (!await waiter.Task.ConfigureAwait(false)) throw new InvalidOperationException("Bluetooth write failed.");
            }
            finally { _pending.TryRemove(ticket, out _); }
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _active = null;
            OASISEdgeBleStop();
            foreach (var waiter in _pending.Values) waiter.TrySetCanceled();
            _peers.Clear();
        }
    }
}
#endif
