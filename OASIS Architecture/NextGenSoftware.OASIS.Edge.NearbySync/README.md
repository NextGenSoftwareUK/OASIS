# NextGenSoftware.OASIS.Edge.NearbySync

Nearby-device HyperDrive sync for the OASIS Edge Runtime: BLE, LAN/Wi-Fi Direct and multi-hop mesh relay with signed envelopes. Implements `IHyperDriveSyncTransport`, so the Edge runtime's outbox, cursors and conflict handling work unchanged. Forwarding an offline session through a nearby device is not available yet: `NearbyPeerSyncTransport` refuses an exchange that carries an offline-session grant (`NEARBY_SESSION_FORWARDING_UNAVAILABLE`) and sends nothing. See `Docs/Devs/EDGE_OFFLINE_MESSAGING.md`.
