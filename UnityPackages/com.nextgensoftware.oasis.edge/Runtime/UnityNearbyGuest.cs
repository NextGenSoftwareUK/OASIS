using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Edge.NearbySync;

namespace NextGenSoftware.OASIS.Edge.Unity
{
    /// <summary>Foreground-only, in-person guest link. The app owns consent and closes on pause.</summary>
    public sealed class UnityNearbyGuest : IDisposable
    {
        private readonly IBleGattPort _radio;
        private readonly NearbyGuestSession _guest;
        public string PeerId => _guest.PeerId;
        public bool Closed { get; private set; }
        public string Comparison => _guest.Comparison;
        public NearbyNode Node => _guest.Node;

        public static bool Supported
        {
            get
            {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public UnityNearbyGuest(bool host)
        {
            if (!Supported) throw new PlatformNotSupportedException();
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                var radio = new UnityAndroidBlePort(host);
                radio.RadioFailed += OnRadioFailure;
                _radio = radio;
#elif UNITY_IOS && !UNITY_EDITOR
                var radio = new UnityIosBlePort(host);
                radio.RadioFailed += OnRadioFailure;
                _radio = radio;
#else
                _radio = null;
#endif
                _guest = new NearbyGuestSession(_radio);
            }
            catch { Dispose(); throw; }
        }

        private void OnRadioFailure(int code) => Dispose();

        public async Task ExchangeAsync(CancellationToken token = default)
        {
            try { await _guest.ExchangeAsync(token); }
            catch { Dispose(); throw; }
        }

        public void Confirm(string comparison)
        {
            try { _guest.Confirm(comparison); }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (Closed) return;
            Closed = true;
            try { _guest?.Dispose(); }
            finally { (_radio as IDisposable)?.Dispose(); }
        }
    }
}
