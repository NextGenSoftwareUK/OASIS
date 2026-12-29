using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Android.Bluetooth;
using Android.Content;

namespace NextGenSoftware.OASIS.Edge.NearbySync.Ble;

/// <summary>One outgoing GATT connection. Android allows a single GATT operation at a time, so writes are serialised.</summary>
internal sealed class AndroidBleCentralLink : BluetoothGattCallback
{
    private static readonly Java.Util.UUID ClientConfig = Java.Util.UUID.FromString("00002902-0000-1000-8000-00805f9b34fb")!;
    private readonly string _id;
    private readonly Action<byte[]> _received;
    private readonly Action<int> _mtuChanged;
    private readonly Action _closed;
    private readonly SemaphoreSlim _write = new(1, 1);
    private TaskCompletionSource<bool>? _written;
    private BluetoothGatt? _gatt;
    private BluetoothGattCharacteristic? _rx;
    private volatile bool _subscribed;
    public bool Ready => _subscribed && _gatt != null && _rx != null;

    public AndroidBleCentralLink(string id, Action<byte[]> received, Action<int> mtuChanged, Action closed)
    {
        _id = id;
        _received = received;
        _mtuChanged = mtuChanged;
        _closed = closed;
    }

    public void Connect(Context context, BluetoothDevice device) => _gatt = device.ConnectGatt(context, false, this, BluetoothTransports.Le);

    public async Task WriteAsync(byte[] value, CancellationToken cancellationToken)
    {
        if (_gatt == null || _rx == null) throw new InvalidOperationException($"Bluetooth connection to {_id} is not ready.");
        await _write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _written = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
#pragma warning disable CA1422 // the value-passing overload exists only from API 33
            _rx.SetValue(value);
            if (!_gatt.WriteCharacteristic(_rx))
#pragma warning restore CA1422
                throw new InvalidOperationException($"Bluetooth refused a write to {_id}.");
            if (!await _written.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException($"Bluetooth failed to write to {_id}.");
        }
        finally { _write.Release(); }
    }

    public void Close()
    {
        _subscribed = false;
        _written?.TrySetCanceled();
        _gatt?.Close();
        _gatt = null;
        _rx = null;
    }

    public override void OnConnectionStateChange(BluetoothGatt? gatt, GattStatus status, ProfileState newState)
    {
        if (newState == ProfileState.Connected)
        {
            if (gatt != null && !gatt.RequestMtu(BleGattProfile.PreferredMtu))
                gatt.DiscoverServices();
        }
        else if (newState == ProfileState.Disconnected)
        {
            Close();
            _closed();
        }
    }

    public override void OnMtuChanged(BluetoothGatt? gatt, int mtu, GattStatus status)
    {
        if (status == GattStatus.Success) _mtuChanged(mtu);
        gatt?.DiscoverServices();
    }

    public override void OnServicesDiscovered(BluetoothGatt? gatt, GattStatus status)
    {
        var service = gatt?.GetService(Java.Util.UUID.FromString(BleGattProfile.Service.ToString()));
        var tx = service?.GetCharacteristic(Java.Util.UUID.FromString(BleGattProfile.TxCharacteristic.ToString()));
        _rx = service?.GetCharacteristic(Java.Util.UUID.FromString(BleGattProfile.RxCharacteristic.ToString()));
        if (gatt == null || tx == null || _rx == null || !gatt.SetCharacteristicNotification(tx, true))
        {
            gatt?.Disconnect();
            return;
        }
        var descriptor = tx.GetDescriptor(ClientConfig);
        if (descriptor == null) { gatt.Disconnect(); return; }
#pragma warning disable CA1422
        descriptor.SetValue(BluetoothGattDescriptor.EnableNotificationValue!.ToArray());
        if (!gatt.WriteDescriptor(descriptor)) gatt.Disconnect();
#pragma warning restore CA1422
    }

    public override void OnDescriptorWrite(BluetoothGatt? gatt, BluetoothGattDescriptor? descriptor, GattStatus status)
    {
        if (descriptor?.Uuid?.Equals(ClientConfig) != true) return;
        _subscribed = status == GattStatus.Success;
        if (!_subscribed) gatt?.Disconnect();
    }

    public override void OnCharacteristicWrite(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic, GattStatus status) =>
        _written?.TrySetResult(status == GattStatus.Success);

#pragma warning disable CA1422, CS0672 // this overload is the one delivered on every supported API level
    public override void OnCharacteristicChanged(BluetoothGatt? gatt, BluetoothGattCharacteristic? characteristic)
    {
        var value = characteristic?.GetValue();
        if (value != null) _received(value);
    }
#pragma warning restore CA1422, CS0672
}
