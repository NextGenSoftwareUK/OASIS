# OASIS nearby sync: Bluetooth LE ports

`IBleGattPort` implementations for .NET Android and .NET iOS hosts (for example .NET MAUI). Each device is both a
peripheral and a central on the `BleGattProfile` service. Pass the port to `BleNearbyLink`.

```csharp
var port = new AndroidBleGattPort(Android.App.Application.Context);   // iOS: new AppleBleGattPort()
port.Start();
var link = new BleNearbyLink(port);
```

The host app must declare and request the platform permissions: Android `BLUETOOTH_SCAN`, `BLUETOOTH_CONNECT`,
`BLUETOOTH_ADVERTISE` (API 31+) or `ACCESS_FINE_LOCATION` (older); iOS `NSBluetoothAlwaysUsageDescription`.

Unity hosts cannot use these assemblies; they need a native plugin. Compiled only: not yet verified on devices.
