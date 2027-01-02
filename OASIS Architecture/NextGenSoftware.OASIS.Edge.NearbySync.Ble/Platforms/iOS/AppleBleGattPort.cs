using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CoreBluetooth;
using CoreFoundation;
using Foundation;

namespace NextGenSoftware.OASIS.Edge.NearbySync.Ble;

/// <summary>
/// Core Bluetooth port (iOS). Central role: scan, connect, subscribe to TX, write RX. Peripheral role: advertise,
/// accept RX writes, notify TX. All Core Bluetooth work runs on one serial queue.
/// </summary>
public sealed class AppleBleGattPort : IBleGattPort, IDisposable
{
    private static readonly CBUUID ServiceId = CBUUID.FromString(BleGattProfile.Service.ToString());
    private static readonly CBUUID RxId = CBUUID.FromString(BleGattProfile.RxCharacteristic.ToString());
    private static readonly CBUUID TxId = CBUUID.FromString(BleGattProfile.TxCharacteristic.ToString());

    private readonly DispatchQueue _queue = new("one.oasisomniverse.nearby.ble");
    private readonly ConcurrentDictionary<string, CBPeripheral> _peripherals = new();
    private readonly ConcurrentDictionary<string, CBCharacteristic> _remoteRx = new();
    private readonly ConcurrentDictionary<string, CBCentral> _subscribers = new();
    private readonly ConcurrentDictionary<string, int> _maximumValue = new();
    private readonly CentralDelegate _centralDelegate;
    private readonly RemotePeripheralDelegate _remoteDelegate;
    private readonly PeripheralManagerDelegate _peripheralDelegate;
    private CBCentralManager? _central;
    private CBPeripheralManager? _peripheral;
    private CBMutableCharacteristic? _tx;
    private TaskCompletionSource<bool>? _readyToNotify;

    public AppleBleGattPort()
    {
        _centralDelegate = new CentralDelegate(this);
        _remoteDelegate = new RemotePeripheralDelegate(this);
        _peripheralDelegate = new PeripheralManagerDelegate(this);
    }

    /// <summary>Core Bluetooth reports the largest value per peer; expose it as the equivalent ATT MTU.</summary>
    public int NegotiatedMtu => _maximumValue.IsEmpty
        ? BleGattProfile.DefaultMtu : _maximumValue.Values.Min() + BleGattProfile.AttOverheadBytes;
    public IReadOnlyCollection<string> ConnectedDeviceIds => _remoteRx.Keys.Union(_subscribers.Keys).ToArray();
    public event Action<string, byte[]>? ValueReceived;

    public void Start()
    {
        _central = new CBCentralManager(_centralDelegate, _queue);
        _peripheral = new CBPeripheralManager(_peripheralDelegate, _queue);
    }

    public async Task WriteAsync(string deviceId, byte[] value, CancellationToken cancellationToken)
    {
        if (_remoteRx.TryGetValue(deviceId, out var rx) && _peripherals.TryGetValue(deviceId, out var peripheral))
        {
            peripheral.WriteValue(NSData.FromArray(value), rx, CBCharacteristicWriteType.WithResponse);
            return;
        }
        if (_peripheral == null || _tx == null || !_subscribers.TryGetValue(deviceId, out var central))
            throw new InvalidOperationException($"No Bluetooth connection to {deviceId}.");
        // UpdateValue returns false while the transmit queue is full; wait until Core Bluetooth says it drained.
        for (;;)
        {
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _readyToNotify = ready;
            if (_peripheral.UpdateValue(NSData.FromArray(value), _tx, new[] { central })) return;
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _readyToNotify?.TrySetCanceled();
        _central?.StopScan();
        foreach (var peripheral in _peripherals.Values) _central?.CancelPeripheralConnection(peripheral);
        _peripheral?.StopAdvertising();
        _central?.Dispose();
        _peripheral?.Dispose();
        _peripherals.Clear();
        _remoteRx.Clear();
        _subscribers.Clear();
        _maximumValue.Clear();
        _central = null;
        _peripheral = null;
    }

    private void Raise(string deviceId, NSData? value)
    {
        if (value != null) ValueReceived?.Invoke(deviceId, value.ToArray());
    }

    private sealed class CentralDelegate(AppleBleGattPort port) : CBCentralManagerDelegate
    {
        public override void UpdatedState(CBCentralManager central)
        {
            if (central.State == CBManagerState.PoweredOn) central.ScanForPeripherals(new[] { ServiceId });
        }

        public override void DiscoveredPeripheral(CBCentralManager central, CBPeripheral peripheral,
            NSDictionary advertisementData, NSNumber RSSI)
        {
            if (port._peripherals.TryAdd(peripheral.Identifier.AsString(), peripheral)) central.ConnectPeripheral(peripheral);
        }

        public override void ConnectedPeripheral(CBCentralManager central, CBPeripheral peripheral)
        {
            peripheral.Delegate = port._remoteDelegate;
            peripheral.DiscoverServices(new[] { ServiceId });
        }

        public override void DisconnectedPeripheral(CBCentralManager central, CBPeripheral peripheral, NSError? error) => Forget(peripheral);
        public override void FailedToConnectPeripheral(CBCentralManager central, CBPeripheral peripheral, NSError? error) => Forget(peripheral);

        private void Forget(CBPeripheral peripheral)
        {
            var id = peripheral.Identifier.AsString();
            port._peripherals.TryRemove(id, out _);
            port._remoteRx.TryRemove(id, out _);
            port._maximumValue.TryRemove(id, out _);
        }
    }

    private sealed class RemotePeripheralDelegate(AppleBleGattPort port) : CBPeripheralDelegate
    {
        public override void DiscoveredService(CBPeripheral peripheral, NSError? error)
        {
            foreach (var service in peripheral.Services ?? Array.Empty<CBService>())
                peripheral.DiscoverCharacteristics(new[] { RxId, TxId }, service);
        }

        public override void DiscoveredCharacteristics(CBPeripheral peripheral, CBService service, NSError? error)
        {
            var id = peripheral.Identifier.AsString();
            foreach (var characteristic in service.Characteristics ?? Array.Empty<CBCharacteristic>())
            {
                if (characteristic.UUID.Equals(TxId)) peripheral.SetNotifyValue(true, characteristic);
                if (!characteristic.UUID.Equals(RxId)) continue;
                port._maximumValue[id] = (int)peripheral.GetMaximumWriteValueLength(CBCharacteristicWriteType.WithoutResponse);
                port._remoteRx[id] = characteristic;
            }
        }

        public override void UpdatedCharacterteristicValue(CBPeripheral peripheral, CBCharacteristic characteristic, NSError? error)
        {
            if (error == null && characteristic.UUID.Equals(TxId))
                port.Raise(peripheral.Identifier.AsString(), characteristic.Value);
        }
    }

    private sealed class PeripheralManagerDelegate(AppleBleGattPort port) : CBPeripheralManagerDelegate
    {
        public override void StateUpdated(CBPeripheralManager peripheral)
        {
            if (peripheral.State != CBManagerState.PoweredOn) return;
            var service = new CBMutableService(ServiceId, true);
            var rx = new CBMutableCharacteristic(RxId,
                CBCharacteristicProperties.Write | CBCharacteristicProperties.WriteWithoutResponse, null, CBAttributePermissions.Writeable);
            port._tx = new CBMutableCharacteristic(TxId, CBCharacteristicProperties.Notify, null, CBAttributePermissions.Readable);
            service.Characteristics = new CBCharacteristic[] { rx, port._tx };
            peripheral.AddService(service);
            peripheral.StartAdvertising(new StartAdvertisingOptions { ServicesUUID = new[] { ServiceId } });
        }

        public override void CharacteristicSubscribed(CBPeripheralManager peripheral, CBCentral central, CBCharacteristic characteristic)
        {
            var id = central.Identifier.AsString();
            port._subscribers[id] = central;
            port._maximumValue[id] = (int)central.MaximumUpdateValueLength;
        }

        public override void CharacteristicUnsubscribed(CBPeripheralManager peripheral, CBCentral central, CBCharacteristic characteristic)
        {
            var id = central.Identifier.AsString();
            port._subscribers.TryRemove(id, out _);
            port._maximumValue.TryRemove(id, out _);
        }

        public override void WriteRequestsReceived(CBPeripheralManager peripheral, CBATTRequest[] requests)
        {
            foreach (var request in requests) port.Raise(request.Central.Identifier.AsString(), request.Value);
            if (requests.Length > 0) peripheral.RespondToRequest(requests[0], CBATTError.Success);
        }

        public override void ReadyToUpdateSubscribers(CBPeripheralManager peripheral) => port._readyToNotify?.TrySetResult(true);
    }
}
