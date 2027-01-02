package one.oasisomniverse.edge;

import android.bluetooth.*;
import android.bluetooth.le.*;
import android.content.Context;
import android.os.ParcelUuid;
import android.util.Base64;
import java.util.*;
import java.util.concurrent.ConcurrentHashMap;

/** Unity host adapter. Network identity and trust belong to Edge, never to a radio address. */
@SuppressWarnings("deprecation")
public final class EdgeBlePort implements AutoCloseable {
    public interface Events {
        void peer(String id, boolean ready);
        void frame(String id, String bytes);
        void sent(int ticket, boolean success);
        void failed(int code);
    }
    private static final UUID SERVICE = UUID.fromString("0a51500b-1e5e-4f0d-9a3b-0a5150e00001");
    private static final UUID RX = UUID.fromString("0a51500b-1e5e-4f0d-9a3b-0a5150e00002");
    private static final UUID TX = UUID.fromString("0a51500b-1e5e-4f0d-9a3b-0a5150e00003");
    private static final UUID CONFIG = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb");
    private final Events events;
    private final Context context;
    private final BluetoothManager manager;
    private final Map<String,BluetoothDevice> subscribers = new ConcurrentHashMap<>();
    private final Map<String,BluetoothGatt> clients = new ConcurrentHashMap<>();
    private BluetoothGattServer server;
    private BluetoothGattCharacteristic tx;
    private BluetoothLeScanner scanner;
    private BluetoothLeAdvertiser advertiser;
    private volatile boolean closed;
    private String writing;
    private int ticket;

    public EdgeBlePort(Context context, Events events) {
        this.context = context.getApplicationContext();
        this.events = events;
        manager = (BluetoothManager)context.getSystemService(Context.BLUETOOTH_SERVICE);
    }

    public synchronized void start(boolean host) {
        if (closed || server != null || scanner != null) throw new IllegalStateException();
        BluetoothAdapter adapter = manager.getAdapter();
        if (adapter == null || !adapter.isEnabled()) throw new IllegalStateException("Bluetooth unavailable");
        if (host) {
            advertiser = adapter.getBluetoothLeAdvertiser();
            if (advertiser == null) throw new IllegalStateException("Advertising unavailable");
            server = manager.openGattServer(context, peripheral);
            if (server == null) throw new IllegalStateException("GATT unavailable");
            BluetoothGattService service = new BluetoothGattService(SERVICE, BluetoothGattService.SERVICE_TYPE_PRIMARY);
            service.addCharacteristic(new BluetoothGattCharacteristic(RX,
                BluetoothGattCharacteristic.PROPERTY_WRITE | BluetoothGattCharacteristic.PROPERTY_WRITE_NO_RESPONSE,
                BluetoothGattCharacteristic.PERMISSION_WRITE));
            tx = new BluetoothGattCharacteristic(TX, BluetoothGattCharacteristic.PROPERTY_NOTIFY, 0);
            tx.addDescriptor(new BluetoothGattDescriptor(CONFIG, BluetoothGattDescriptor.PERMISSION_WRITE));
            service.addCharacteristic(tx);
            if (!server.addService(service)) throw new IllegalStateException("Cannot add nearby service");
        } else {
            scanner = adapter.getBluetoothLeScanner();
            if (scanner == null) throw new IllegalStateException("Scanning unavailable");
            scanner.startScan(Collections.singletonList(new ScanFilter.Builder().setServiceUuid(new ParcelUuid(SERVICE)).build()),
                new ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_POWER).build(), scan);
        }
    }

    private final AdvertiseCallback advertising = new AdvertiseCallback() {
        @Override public void onStartFailure(int code) { if (!closed) events.failed(code); }
    };
    private final ScanCallback scan = new ScanCallback() {
        @Override public void onScanFailed(int code) { if (!closed) events.failed(code); }
        @Override public void onScanResult(int type, ScanResult result) {
            BluetoothDevice device = result.getDevice();
            synchronized (EdgeBlePort.this) {
                if (closed || clients.size() >= 4 || clients.containsKey(device.getAddress())) return;
                BluetoothGatt client = device.connectGatt(context, false, central, BluetoothDevice.TRANSPORT_LE);
                if (client != null) clients.put(device.getAddress(), client);
            }
        }
    };

    private void receive(BluetoothDevice device, byte[] bytes) {
        if (!closed && bytes != null && bytes.length > 0 && bytes.length <= 512)
            events.frame(device.getAddress(), Base64.encodeToString(bytes, Base64.NO_WRAP));
    }
    private final BluetoothGattServerCallback peripheral = new BluetoothGattServerCallback() {
        @Override public void onServiceAdded(int status, BluetoothGattService service) {
            synchronized (EdgeBlePort.this) {
                if (closed) return;
                if (status != BluetoothGatt.GATT_SUCCESS) { events.failed(status); return; }
                advertiser.startAdvertising(new AdvertiseSettings.Builder().setConnectable(true).build(),
                    new AdvertiseData.Builder().addServiceUuid(new ParcelUuid(SERVICE)).build(), advertising);
            }
        }
        @Override public void onDescriptorWriteRequest(BluetoothDevice device, int id, BluetoothGattDescriptor descriptor,
                boolean prepared, boolean respond, int offset, byte[] value) {
            if (closed) return;
            boolean enable = Arrays.equals(value, BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE);
            boolean valid = !prepared && offset == 0 && CONFIG.equals(descriptor.getUuid()) &&
                (enable || Arrays.equals(value, BluetoothGattDescriptor.DISABLE_NOTIFICATION_VALUE));
            if (valid) {
                if (enable) subscribers.put(device.getAddress(), device);
                else subscribers.remove(device.getAddress());
            }
            if (respond) server.sendResponse(device, id, valid ? BluetoothGatt.GATT_SUCCESS : BluetoothGatt.GATT_FAILURE, 0, null);
            if (valid) events.peer(device.getAddress(), enable);
        }
        @Override public void onCharacteristicWriteRequest(BluetoothDevice device, int id, BluetoothGattCharacteristic c,
                boolean prepared, boolean respond, int offset, byte[] value) {
            if (closed) return;
            boolean valid = !prepared && offset == 0 && RX.equals(c.getUuid()) && subscribers.containsKey(device.getAddress())
                && value != null && value.length > 0 && value.length <= 512;
            if (respond) server.sendResponse(device, id, valid ? BluetoothGatt.GATT_SUCCESS : BluetoothGatt.GATT_FAILURE, 0, null);
            if (valid) receive(device, value);
        }
        @Override public void onConnectionStateChange(BluetoothDevice device, int status, int state) {
            if (!closed && state == BluetoothProfile.STATE_DISCONNECTED) {
                subscribers.remove(device.getAddress());
                complete(device, false);
                events.peer(device.getAddress(), false);
            }
        }
        @Override public void onNotificationSent(BluetoothDevice device, int status) {
            complete(device, status == BluetoothGatt.GATT_SUCCESS);
        }
    };
    private final BluetoothGattCallback central = new BluetoothGattCallback() {
        @Override public void onConnectionStateChange(BluetoothGatt g, int status, int state) {
            if (closed) return;
            if (state == BluetoothProfile.STATE_CONNECTED && status == BluetoothGatt.GATT_SUCCESS && g.discoverServices()) return;
            String id = g.getDevice().getAddress();
            if (clients.remove(id, g)) {
                complete(g.getDevice(), false);
                events.peer(id, false);
            }
            g.close();
        }
        @Override public void onServicesDiscovered(BluetoothGatt g, int status) {
            if (closed) return;
            BluetoothGattService service = g.getService(SERVICE);
            BluetoothGattCharacteristic notify = service == null ? null : service.getCharacteristic(TX);
            BluetoothGattDescriptor config = notify == null ? null : notify.getDescriptor(CONFIG);
            if (status != BluetoothGatt.GATT_SUCCESS || config == null || service.getCharacteristic(RX) == null ||
                !g.setCharacteristicNotification(notify, true) ||
                !config.setValue(BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE) || !g.writeDescriptor(config)) g.disconnect();
        }
        @Override public void onDescriptorWrite(BluetoothGatt g, BluetoothGattDescriptor d, int status) {
            if (closed || !CONFIG.equals(d.getUuid())) return;
            if (status == BluetoothGatt.GATT_SUCCESS) events.peer(g.getDevice().getAddress(), true);
            else g.disconnect();
        }
        @Override public void onCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic c) {
            if (TX.equals(c.getUuid())) receive(g.getDevice(), c.getValue());
        }
        @Override public void onCharacteristicWrite(BluetoothGatt g, BluetoothGattCharacteristic c, int status) {
            if (RX.equals(c.getUuid())) complete(g.getDevice(), status == BluetoothGatt.GATT_SUCCESS);
        }
    };

    private synchronized void complete(BluetoothDevice device, boolean ok) {
        if (closed || !device.getAddress().equals(writing)) return;
        writing = null;
        events.sent(ticket, ok);
    }

    // BleNearbyLink serializes frames. Use the baseline ATT payload for all devices.
    public synchronized boolean send(String id, String data, int sequence) {
        if (closed || writing != null) return false;
        byte[] bytes = Base64.decode(data, Base64.NO_WRAP);
        if (bytes.length == 0 || bytes.length > 20) return false;
        ticket = sequence;
        writing = id;
        boolean accepted = false;
        try {
            BluetoothDevice device = subscribers.get(id);
            if (device != null) {
                accepted = tx.setValue(bytes) && server.notifyCharacteristicChanged(device, tx, false);
            } else {
                BluetoothGatt g = clients.get(id);
                BluetoothGattService service = g == null ? null : g.getService(SERVICE);
                BluetoothGattCharacteristic rx = service == null ? null : service.getCharacteristic(RX);
                if (rx != null) {
                    rx.setWriteType(BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT);
                    accepted = rx.setValue(bytes) && g.writeCharacteristic(rx);
                }
            }
            return accepted;
        } finally { if (!accepted) writing = null; }
    }

    @Override public synchronized void close() {
        if (closed) return;
        closed = true;
        try { if (scanner != null) scanner.stopScan(scan); } catch (SecurityException ignored) {}
        try { if (advertiser != null) advertiser.stopAdvertising(advertising); } catch (SecurityException ignored) {}
        for (BluetoothGatt g : clients.values()) {
            try { g.close(); } catch (SecurityException ignored) {}
        }
        clients.clear();
        subscribers.clear();
        try { if (server != null) server.close(); } catch (SecurityException ignored) {}
    }
}
