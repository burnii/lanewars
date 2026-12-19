using System;
using Godot;

namespace LaneWars.Fx;

/// <summary>
/// The sound of one building under construction (docs/AUDIO.md §5.13): either its one-shots
/// scattered at random intervals (hammer and saw, or creaking growth) or its loop, never both;
/// which of the two is config/audio.json ("construction"). The sounds themselves are the ones the
/// audio manifest lists for the building. Owned and stepped by the building's view.
/// </summary>
public sealed class ConstructionSounds
{
    private readonly AudioPool _pool;
    private readonly string[] _oneShots;
    private readonly string _loop;
    private readonly Random _rng = new();
    private float _wait;
    private int _loopHandle;
    private bool _active;

    public ConstructionSounds(AudioPool pool, string buildingId, string race)
    {
        _pool = pool;
        // A building the manifest does not list yet borrows the sounds of its race.
        var id = pool.BuildingSound(buildingId, "place").Length > 0 || pool.BuildingSounds(buildingId, "construct_oneshots").Length > 0
            ? buildingId
            : pool.BuildingOfRace(race);
        _oneShots = pool.BuildingSounds(id, "construct_oneshots");
        _loop = pool.BuildingSound(id, "construct_loop");
    }

    public bool Active => _active;

    public void SetActive(bool active)
    {
        if (active == _active) return;
        _active = active;
        _wait = 0.15f;
        if (active) return;
        _pool.Stop(_loopHandle);
        _loopHandle = 0;
    }

    /// <summary>Call every frame while the building is under construction.</summary>
    public void Step(float delta, Vector3 position)
    {
        if (!_active) return;
        var settings = _pool.Settings;
        if (!settings.ConstructionOneShots || _oneShots.Length == 0)
        {
            // The loop; asked for again if a nearer site took its voice in the meantime.
            if (_loop.Length > 0 && !_pool.IsActive(_loopHandle))
            {
                _wait -= delta;
                if (_wait > 0f) return;
                _wait = 1.5f;
                _loopHandle = _pool.Play(_loop, position);
            }
            return;
        }
        _wait -= delta;
        if (_wait > 0f) return;
        var range = settings.ConstructionIntervalSec;
        _wait = Mathf.Lerp(range.X, range.Y, (float)_rng.NextDouble());
        _pool.Play(Pick(settings), position);
    }

    private string Pick(AudioSettings settings)
    {
        var total = 0f;
        for (var i = 0; i < _oneShots.Length; i++) total += Weight(settings, i);
        var roll = (float)_rng.NextDouble() * total;
        for (var i = 0; i < _oneShots.Length; i++)
        {
            roll -= Weight(settings, i);
            if (roll <= 0f) return _oneShots[i];
        }
        return _oneShots[^1];
    }

    private static float Weight(AudioSettings settings, int index)
        => index < settings.ConstructionWeights.Count ? Mathf.Max(settings.ConstructionWeights[index], 0.01f) : 1f;
}
