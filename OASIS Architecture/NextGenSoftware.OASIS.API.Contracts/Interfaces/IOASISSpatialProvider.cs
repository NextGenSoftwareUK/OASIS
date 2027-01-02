using System;

namespace NextGenSoftware.OASIS.API.Contracts.Interfaces
{
    public enum SpatialMode { Augmented, Virtual }

    [Flags]
    public enum SpatialFeature
    {
        None = 0, Tracking = 1, LocalAnchors = 2, PlanePlacement = 4,
        PersistentAnchors = 8, Localization = 16, Mesh = 32, Depth = 64,
        Semantics = 128, ObjectRecognition = 256, HandTracking = 512,
        Gestures = 1024, Gaze = 2048, Voice = 4096, SharedSpace = 8192,
        Rendering = 16384
    }

    /// <summary>
    /// Describes a spatial session supplied by the host engine. Queries must not
    /// start a camera, prompt for permissions or change the active session.
    /// </summary>
    public interface IOASISSpatialProvider
    {
        // Stable provider identifier, independent of display name and locale.
        string Id { get; }
        SpatialMode Mode { get; }
        bool Available { get; }
        // Report only features usable on this device with the current permissions.
        SpatialFeature Capabilities(bool online);
    }
}
