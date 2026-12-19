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

/// <summary>
/// Tears down one of the player's own buildings (not the castle). The cells are free at once and part of the
/// gold spent on the building comes back; see <see cref="Match.GetDemolishRefund"/>.
/// </summary>
/// <param name="BuildingId">Entity id of the building to demolish.</param>
public sealed record DemolishBuildingCommand(int Player, int BuildingId) : Command(Player);

/// <summary>
/// Calls the player's emergency power on a point inside their own build zone. After a short warning every enemy
/// unit in the circle is destroyed. See <see cref="LastResortDef"/> and <see cref="PlayerState.LastResortCharges"/>.
/// </summary>
/// <param name="X">World position of the centre, millimetres.</param>
/// <param name="Y">World position of the centre, millimetres.</param>
public sealed record UseLastResortCommand(int Player, int X, int Y) : Command(Player);

/// <summary>The next level of an upgrade at one building, as <see cref="Match.GetUpgradeOffer"/> reports it.</summary>
/// <param name="Level">Levels the building already has.</param>
/// <param name="MaxLevel">1 for a morph.</param>
/// <param name="GoldCost">Price of the next level at this building; 0 once <paramref name="Level"/> equals <paramref name="MaxLevel"/>.</param>
/// <param name="Ticks">How long the next level takes.</param>
/// <param name="Result"><see cref="CommandResult.Ok"/> if the player could buy it now, else the reason.</param>
public readonly record struct UpgradeOffer(UpgradeDef Upgrade, int Level, int MaxLevel, int GoldCost, int SpecialCost, int Ticks, CommandResult Result);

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
    /// <summary>The castle cannot be demolished.</summary>
    CannotDemolishCastle,
    /// <summary>Every charge of the Last Resort has been used (or the power is switched off in the data).</summary>
    LastResortNoCharges,
    /// <summary>The Last Resort was used a moment ago; see <see cref="PlayerState.LastResortCooldownTicks"/>.</summary>
    LastResortOnCooldown,
    /// <summary>The target point is not inside the player's own build zone.</summary>
    LastResortOutsideOwnZone,
}
