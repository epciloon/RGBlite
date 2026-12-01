using RGBlight.Core;

namespace RGBlight.Devices;

/// <summary>A source of fixtures that can push frames to hardware. Each backend owns its own worker thread.</summary>
public interface ILightBackend : IDisposable
{
    string Name { get; }
    /// <summary>Human-readable status for the tray / editor.</summary>
    string Status { get; }
    IReadOnlyList<Fixture> Fixtures { get; }

    /// <summary>Raised (on a worker thread) when the fixture list changes, e.g. after (re)connecting.</summary>
    event Action FixturesChanged;

    void Start();
    /// <summary>Called by the engine after it has written new colors into the fixtures.</summary>
    void Submit();
}
