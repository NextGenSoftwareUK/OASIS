using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.OS;

namespace NextGenSoftware.OASIS.Edge.NearbySync.Ble;

/// <summary>
/// Android port. Central role: scan, connect, request a large MTU, subscribe to TX, write RX.
/// Peripheral role: advertise, accept RX writes, notify TX. The host must hold the Bluetooth runtime permissions.
/// </summary>
public sealed class AndroidBleGattPort : IBleGattPort, IDisposable
{
    private static readonly Java.Util.UUID ClientConfig = Java.Util.UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;
    private static Java.Util.UUID Uuid(Guid id) => Java.Util.UUID.FromString(id.ToString())!;

    private readonly Context _context;
    private readonly BluetoothManager _manager;
    private readonly ConcurrentDictionary<string, AndroidBleCentralLink> _asCentral = new();
    private readonly ConcurrentDictionary<string, BluetoothDevice> _subscribers = new();
    private readonly ConcurrentDictionary<string, int> _mtu = new();
    private readonly SemaphoreSlim _notify = new(1, 1);
    private TaskCompletionSource<bool>? _notifySent;
    private BluetoothGattServer? _server;
    private BluetoothGattCharacteristic? _tx;
    private ScanCallbackImpl? _scan;
    private AdvertiseCallbackImpl? _advertise;

    public AndroidBleGattPort(Context context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _manager = (BluetoothManager)(context.GetSystemService(Context.BluetoothService)
                   ?? throw new InvalidOperationException("This device has no Bluetooth service."));
    }

    /// <summary>The smallest MTU across connected peers, so one frame size suits them all.</summary>
    public int NegotiatedMtu => _mtu.IsEmpty ? BleGattProfile.DefaultMtu : _mtu.Values.Min();
    public IReadOnlyCollection<string> ConnectedDeviceIds => _asCentral.Where(pair => pair.Value.Ready).Select(pair => pair.Key).Union(_subscribers.Keys).ToArray();
    public event Action<string, byte[]>? ValueReceived;

    public void Start()
    {
        var adapter = _manager.Adapter;
        if (adapter is not { IsEnabled: true }) throw new InvalidOperationException("Bluetooth is turned off.");

        _server = _manager.OpenGattServer(_context, new ServerCallback(this))
                  ?? throw new InvalidOperationException("Could not open the GATT server.");
        var service = new BluetoothGattService(Uuid(BleGattProfile.Service), GattServiceType.Primary);
        var rx = new BluetoothGattCharacteristic(Uuid(BleGattProfile.RxCharacteristic),
            GattProperty.Write | GattProperty.WriteNoResponse, GattPermission.Write);
        _tx = new BluetoothGattCharacteristic(Uuid(BleGattProfile.TxCharacteristic), GattProperty.Notify, GattPermission.Read);
        _tx.AddDescriptor(new BluetoothGattDescriptor(ClientConfig, GattDescriptorPermission.Read | GattDescriptorPermission.Write));
        service.AddCharacteristic(rx);
        service.AddCharacteristic(_tx);
        _server.AddService(service);

        var parcel = new ParcelUuid(Uuid(BleGattProfile.Service));
        _advertise = new AdvertiseCallbackImpl();
        adapter.BluetoothLeAdvertiser?.StartAdvertising(
            new AdvertiseSettings.Builder().SetConnectable(true)!.Build(),
            new AdvertiseData.Builder().AddServiceUuid(parcel)!.Build(), _advertise);

        _scan = new ScanCallbackImpl(this);
        adapter.BluetoothLeScanner?.StartScan(
            new List<ScanFilter> { new ScanFilter.Builder().SetServiceUuid(parcel)!.Build()! },
            new ScanSettings.Builder().Build(), _scan);
    }

    public async Task WriteAsync(string deviceId, byte[] value, CancellationToken cancellationToken)
    {
        if (_asCentral.TryGetValue(deviceId, out var central) && central.Ready)
        {
            await central.WriteAsync(value, cancellationToken).ConfigureAwait(false);
            return;
        }
        if (_server == null || _tx == null || !_subscribers.TryGetValue(deviceId, out var device))
            throw new InvalidOperationException($"No Bluetooth connection to {deviceId}.");
        await _notify.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _notifySent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
#pragma warning disable CA1422 // the value-passing overload exists only from API 33
            _tx.SetValue(value);
            if (!_server.NotifyCharacteristicChanged(device, _tx, false))
#pragma warning restore CA1422
                throw new InvalidOperationException($"Bluetooth refused a notification to {deviceId}.");
            if (!await _notifySent.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException($"Bluetooth failed to notify {deviceId}.");
        }
        finally { _notify.Release(); }
    }

    public void Dispose()
    {
        var adapter = _manager.Adapter;
        if (_scan != null) adapter?.BluetoothLeScanner?.StopScan(_scan);
        if (_advertise != null) adapter?.BluetoothLeAdvertiser?.StopAdvertising(_advertise);
        foreach (var link in _asCentral.Values) link.Close();
        _asCentral.Clear();
        _notifySent?.TrySetCanceled();
        _subscribers.Clear();
        _mtu.Clear();
        _server?.Close();
        _server = null;
    }

    private void Raise(string deviceId, byte[] value) => ValueReceived?.Invoke(deviceId, value);

    private void Found(BluetoothDevice device)
    {
        var id = device.Address!;
        if (_asCentral.ContainsKey(id)) return;
        var link = new AndroidBleCentralLink(id,
            value => Raise(id, value),
            mtu => _mtu[id] = mtu,
            () => { _asCentral.TryRemove(id, out _); _mtu.TryRemove(id, out _); });
        if (_asCentral.TryAdd(id, link)) link.Connect(_context, device);
    }

    private sealed class AdvertiseCallbackImpl : AdvertiseCallback { }

    private sealed class ScanCallbackImpl(AndroidBleGattPort port) : ScanCallback
    {
        public override void OnScanResult(ScanCallbackType callbackType, ScanResult? result)
        {
            if (result?.Device != null) port.Found(result.Device);
        }
    }

    private sealed class ServerCallback(AndroidBleGattPort port) : BluetoothGattServerCallback
    {
        public override void OnConnectionStateChange(BluetoothDevice? device, ProfileState status, ProfileState newState)
        {
            if (device?.Address == null || newState != ProfileState.Disconnected) return;
            port._subscribers.TryRemove(device.Address, out _);
            port._mtu.TryRemove(device.Address, out _);
        }

        public override void OnMtuChanged(BluetoothDevice? device, int mtu)
        {
            if (device?.Address != null) port._mtu[device.Address] = mtu;
        }

        public override void OnCharacteristicWriteRequest(BluetoothDevice? device, int requestId,
            BluetoothGattCharacteristic? characteristic, bool preparedWrite, bool responseNeeded, int offset, byte[]? value)
        {
            if (responseNeeded && device != null) port._server?.SendResponse(device, requestId, GattStatus.Success, 0, null!);
            if (device?.Address != null && value != null) port.Raise(device.Address, value);
        }

        public override void OnDescriptorWriteRequest(BluetoothDevice? device, int requestId, BluetoothGattDescriptor? descriptor,
            bool preparedWrite, bool responseNeeded, int offset, byte[]? value)
        {
            if (device?.Address != null && value is { Length: > 0 })
            {
                if (value[0] != 0) port._subscribers[device.Address] = device;
                else port._subscribers.TryRemove(device.Address, out _);
            }
            if (responseNeeded && device != null) port._server?.SendResponse(device, requestId, GattStatus.Success, 0, null!);
        }

        public override void OnNotificationSent(BluetoothDevice? device, GattStatus status) =>
            port._notifySent?.TrySetResult(status == GattStatus.Success);
    }
}
