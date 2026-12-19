namespace LaneWars.Sim;

/// <summary>
/// A player input. Commands are the only way to change a match. <see cref="ApplyTick"/> is the match tick
/// (<see cref="Match.Tick"/>) at which the command takes effect; 0 means "as soon as possible".
/// </summary>
public abstract record Command(int Player)
{
    public int ApplyTick { get; init; }
}

/// <param name="BuildingTypeId">Id from buildings.json.</param>
/// <param name="Cell">Lowest cell of the footprint in the player's own grid.</param>
public sealed record PlaceBuildingCommand(int Player, string BuildingTypeId, Cell Cell) : Command(Player);

/// <param name="BuildingId">Entity id of the building to upgrade.</param>
/// <param name="UpgradeId">Id from upgrades.json.</param>
public sealed record UpgradeBuildingCommand(int Player, int BuildingId, string UpgradeId) : Command(Player);

/// <summary>Result of checking a command. Anything but <see cref="Ok"/> is the reason for a rejection.</summary>
public enum CommandResult
{
    Ok,
    InvalidPlayer,
    /// <summary>No round is being played (intermission or match over).</summary>
    RoundNotRunning,
    UnknownBuildingType,
    /// <summary>The building belongs to another race.</summary>
    WrongRace,
    /// <summary>Castles and upgrade-only buildings cannot be placed.</summary>
    NotPlaceable,
    OutsideBuildZone,
    CellOccupied,
    NotEnoughGold,
    NotEnoughSpecialResource,
    /// <summary>No living building with that id.</summary>
    UnknownBuilding,
    NotYourBuilding,
    BuildingNotComplete,
    UnknownUpgrade,
    /// <summary>The upgrade is not offered by this building type.</summary>
    UpgradeNotAvailableHere,
    UpgradeAtMaxLevel,
    /// <summary>The building is already working on an upgrade.</summary>
    BuildingBusy,
    /// <summary>Another building is already researching the same upgrade.</summary>
    UpgradeInProgress,
    UnknownCommand,
}
