#import <Foundation/Foundation.h>
#import <CoreBluetooth/CoreBluetooth.h>

// Unity invokes the entry points on its main thread. Core Bluetooth uses the same queue.
typedef void (*EdgeBleCallback)(int kind, const char *peer, const void *bytes, int length, int ticket);
static CBUUID *ServiceId() { return [CBUUID UUIDWithString:@"0a51500b-1e5e-4f0d-9a3b-0a5150e00001"]; }
static CBUUID *RxId() { return [CBUUID UUIDWithString:@"0a51500b-1e5e-4f0d-9a3b-0a5150e00002"]; }
static CBUUID *TxId() { return [CBUUID UUIDWithString:@"0a51500b-1e5e-4f0d-9a3b-0a5150e00003"]; }

@interface OASISEdgeRadio : NSObject<CBCentralManagerDelegate, CBPeripheralManagerDelegate, CBPeripheralDelegate>
@property(nonatomic) EdgeBleCallback callback;
@property(nonatomic,strong) CBCentralManager *scanner;
@property(nonatomic,strong) CBPeripheralManager *host;
@property(nonatomic,strong) CBMutableCharacteristic *tx;
@property(nonatomic,strong) NSMutableDictionary<NSString*,CBPeripheral*> *devices;
@property(nonatomic,strong) NSMutableDictionary<NSString*,CBCharacteristic*> *receivers;
@property(nonatomic,strong) NSMutableDictionary<NSString*,CBCentral*> *subscribers;
@property(nonatomic,strong) NSData *pending;
@property(nonatomic,copy) NSString *writing;
@property(nonatomic) int ticket;
@end

@implementation OASISEdgeRadio
- (void)emit:(int)kind peer:(NSString*)peer data:(NSData*)data ticket:(int)ticket {
    if (_callback) _callback(kind, peer.UTF8String, data.bytes, (int)data.length, ticket);
}
- (void)start:(BOOL)advertise {
    _devices = [NSMutableDictionary dictionary];
    _receivers = [NSMutableDictionary dictionary];
    _subscribers = [NSMutableDictionary dictionary];
    if (advertise) _host = [[CBPeripheralManager alloc] initWithDelegate:self queue:nil];
    else _scanner = [[CBCentralManager alloc] initWithDelegate:self queue:nil];
}
- (void)finish:(BOOL)success {
    if (!_writing) return;
    NSString *peer = _writing;
    _writing = nil;
    _pending = nil;
    [self emit:success ? 3 : 4 peer:peer data:nil ticket:_ticket];
}
- (void)remove:(NSString*)peer {
    [_devices removeObjectForKey:peer];
    [_receivers removeObjectForKey:peer];
    [_subscribers removeObjectForKey:peer];
    if ([_writing isEqualToString:peer]) [self finish:NO];
    [self emit:0 peer:peer data:nil ticket:0];
}
- (void)stop {
    _callback = nullptr;
    _host.delegate = nil;
    _scanner.delegate = nil;
    [_scanner stopScan];
    for (CBPeripheral *p in _devices.allValues) {
        p.delegate = nil;
        [_scanner cancelPeripheralConnection:p];
    }
    [_host stopAdvertising];
    [_host removeAllServices];
}
- (void)centralManagerDidUpdateState:(CBCentralManager*)manager {
    if (manager.state == CBManagerStatePoweredOn)
        [manager scanForPeripheralsWithServices:@[ServiceId()] options:nil];
    else if (manager.state != CBManagerStateUnknown)
        [self emit:5 peer:nil data:nil ticket:(int)manager.state];
}
- (void)centralManager:(CBCentralManager*)manager didDiscoverPeripheral:(CBPeripheral*)device
     advertisementData:(NSDictionary*)data RSSI:(NSNumber*)rssi {
    NSString *key = device.identifier.UUIDString;
    if (!_callback || _devices[key] || _devices.count >= 4) return;
    _devices[key] = device;
    [manager connectPeripheral:device options:nil];
}
- (void)centralManager:(CBCentralManager*)manager didConnectPeripheral:(CBPeripheral*)device {
    device.delegate = self;
    [device discoverServices:@[ServiceId()]];
}
- (void)centralManager:(CBCentralManager*)manager didFailToConnectPeripheral:(CBPeripheral*)device error:(NSError*)error {
    [self remove:device.identifier.UUIDString];
}
- (void)centralManager:(CBCentralManager*)manager didDisconnectPeripheral:(CBPeripheral*)device error:(NSError*)error {
    [self remove:device.identifier.UUIDString];
}
- (void)peripheral:(CBPeripheral*)device didDiscoverServices:(NSError*)error {
    for (CBService *service in device.services) {
        if (!error && [service.UUID isEqual:ServiceId()]) {
            [device discoverCharacteristics:@[RxId(),TxId()] forService:service];
            return;
        }
    }
    [_scanner cancelPeripheralConnection:device];
}
- (void)peripheral:(CBPeripheral*)device didDiscoverCharacteristicsForService:(CBService*)service error:(NSError*)error {
    CBCharacteristic *tx = nil;
    NSString *key = device.identifier.UUIDString;
    for (CBCharacteristic *c in service.characteristics) {
        if ([c.UUID isEqual:RxId()]) _receivers[key] = c;
        if ([c.UUID isEqual:TxId()]) tx = c;
    }
    if (!error && tx && _receivers[key]) [device setNotifyValue:YES forCharacteristic:tx];
    else [_scanner cancelPeripheralConnection:device];
}
- (void)peripheral:(CBPeripheral*)device didUpdateNotificationStateForCharacteristic:(CBCharacteristic*)c error:(NSError*)error {
    if (!error && c.isNotifying && [c.UUID isEqual:TxId()])
        [self emit:1 peer:device.identifier.UUIDString data:nil ticket:0];
    else [_scanner cancelPeripheralConnection:device];
}
- (void)peripheral:(CBPeripheral*)device didUpdateValueForCharacteristic:(CBCharacteristic*)c error:(NSError*)error {
    if (!error && [c.UUID isEqual:TxId()] && c.value.length > 0 && c.value.length <= 512)
        [self emit:2 peer:device.identifier.UUIDString data:c.value ticket:0];
}
- (void)peripheral:(CBPeripheral*)device didWriteValueForCharacteristic:(CBCharacteristic*)c error:(NSError*)error {
    if ([_writing isEqualToString:device.identifier.UUIDString] && [c.UUID isEqual:RxId()]) [self finish:error == nil];
}
- (void)peripheralManagerDidUpdateState:(CBPeripheralManager*)manager {
    if (manager.state != CBManagerStatePoweredOn) {
        if (manager.state != CBManagerStateUnknown) [self emit:5 peer:nil data:nil ticket:(int)manager.state];
        return;
    }
    CBMutableService *service = [[CBMutableService alloc] initWithType:ServiceId() primary:YES];
    CBMutableCharacteristic *rx = [[CBMutableCharacteristic alloc] initWithType:RxId()
        properties:CBCharacteristicPropertyWrite | CBCharacteristicPropertyWriteWithoutResponse
        value:nil permissions:CBAttributePermissionsWriteable];
    _tx = [[CBMutableCharacteristic alloc] initWithType:TxId() properties:CBCharacteristicPropertyNotify
        value:nil permissions:CBAttributePermissionsReadable];
    service.characteristics = @[rx, _tx];
    [manager addService:service];
}
- (void)peripheralManager:(CBPeripheralManager*)manager didAddService:(CBService*)service error:(NSError*)error {
    if (error) [self emit:5 peer:nil data:nil ticket:(int)error.code];
    else [manager startAdvertising:@{CBAdvertisementDataServiceUUIDsKey:@[ServiceId()]}];
}
- (void)peripheralManagerDidStartAdvertising:(CBPeripheralManager*)manager error:(NSError*)error {
    if (error) [self emit:5 peer:nil data:nil ticket:(int)error.code];
}
- (void)peripheralManager:(CBPeripheralManager*)manager central:(CBCentral*)central
    didSubscribeToCharacteristic:(CBCharacteristic*)c {
    NSString *key = central.identifier.UUIDString;
    if (![c.UUID isEqual:TxId()] || _subscribers.count >= 4) return;
    _subscribers[key] = central;
    [self emit:1 peer:key data:nil ticket:0];
}
- (void)peripheralManager:(CBPeripheralManager*)manager central:(CBCentral*)central
    didUnsubscribeFromCharacteristic:(CBCharacteristic*)c {
    [self remove:central.identifier.UUIDString];
}
- (void)peripheralManager:(CBPeripheralManager*)manager didReceiveWriteRequests:(NSArray<CBATTRequest*>*)requests {
    if (!requests.count) return;
    for (CBATTRequest *request in requests) {
        if (![_subscribers objectForKey:request.central.identifier.UUIDString] ||
            ![request.characteristic.UUID isEqual:RxId()] || request.offset || !request.value.length || request.value.length > 512) {
            [manager respondToRequest:requests.firstObject withResult:CBATTErrorWriteNotPermitted];
            return;
        }
    }
    [manager respondToRequest:requests.firstObject withResult:CBATTErrorSuccess];
    for (CBATTRequest *request in requests)
        [self emit:2 peer:request.central.identifier.UUIDString data:request.value ticket:0];
}
- (void)peripheralManagerIsReadyToUpdateSubscribers:(CBPeripheralManager*)manager {
    if (!_pending) return;
    CBCentral *target = _subscribers[_writing];
    if (!target) [self finish:NO];
    else if ([manager updateValue:_pending forCharacteristic:_tx onSubscribedCentrals:@[target]]) [self finish:YES];
}
- (int)send:(NSString*)peer data:(NSData*)data ticket:(int)ticket {
    if (_writing || !_callback || (!_subscribers[peer] && !_receivers[peer])) return 0;
    _writing = peer;
    _ticket = ticket;
    if (_subscribers[peer]) {
        _pending = data;
        [self peripheralManagerIsReadyToUpdateSubscribers:_host];
    } else {
        [_devices[peer] writeValue:data forCharacteristic:_receivers[peer] type:CBCharacteristicWriteWithResponse];
    }
    return 1;
}
@end

static OASISEdgeRadio *activeRadio;
extern "C" int OASISEdgeBleStart(int host, EdgeBleCallback callback) {
    if (activeRadio || !callback || ![NSThread isMainThread] ||
        ![[NSBundle mainBundle] objectForInfoDictionaryKey:@"NSBluetoothAlwaysUsageDescription"]) return 0;
    activeRadio = [OASISEdgeRadio new];
    activeRadio.callback = callback;
    [activeRadio start:host != 0];
    return 1;
}
extern "C" int OASISEdgeBleWrite(const char *peer, const void *bytes, int length, int ticket) {
    if (!peer || !bytes || length < 1 || length > 20 || ![NSThread isMainThread]) return 0;
    return [activeRadio send:[NSString stringWithUTF8String:peer] data:[NSData dataWithBytes:bytes length:length] ticket:ticket];
}
extern "C" void OASISEdgeBleStop() {
    [activeRadio stop];
    activeRadio = nil;
}
