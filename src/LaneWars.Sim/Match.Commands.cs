namespace LaneWars.Sim;

public sealed partial class Match
{
    /// <summary>
    /// Queues a command. A command that should apply as soon as possible is checked against the current state
    /// right away and is not queued if it cannot work; the return value says why. Every command is checked again
    /// on the tick it applies; if it fails then, a <see cref="CommandRejectedEvent"/> is raised. Never throws.
    /// </summary>
    public CommandResult Enqueue(Command command)
    {
        if (command == null) return CommandResult.UnknownCommand;
        if (command.Player < 0 || command.Player > 1) return CommandResult.InvalidPlayer;
        if (Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;

        bool immediate = command.ApplyTick <= Tick + 1;
        if (immediate)
        {
            var result = Check(command);
            if (result != CommandResult.Ok) return result;
        }
        else
        {
            // Scheduled for later (lockstep): gold and cells may change until then, so only the ids are checked now.
            var result = CheckIds(command);
            if (result != CommandResult.Ok) return result;
        }
        _pending.Add(command);
        return CommandResult.Ok;
    }

    /// <summary>
    /// Would a building of this type be accepted at this cell right now? The checks run in a fixed order: ids, zone,
    /// free cells, gold, special resource. So <see cref="CommandResult.NotEnoughGold"/> means the spot itself is fine.
    /// </summary>
    public CommandResult CanPlace(int player, string buildingTypeId, Cell cell)
    {
        if (player < 0 || player > 1) return CommandResult.InvalidPlayer;
        var def = Data.FindBuilding(buildingTypeId);
        if (def == null) return CommandResult.UnknownBuildingType;
        return CanPlace(player, def, cell);
    }

    public CommandResult CanPlace(int player, BuildingDef building, Cell cell)
    {
        if (player < 0 || player > 1) return CommandResult.InvalidPlayer;
        if (Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;
        var state = _players[player];
        if (building.RaceId != state.Race.Id) return CommandResult.WrongRace;
        if (!building.Placeable) return CommandResult.NotPlaceable;
        if (!Data.Map.IsCellInZone(cell, building.FootprintW, building.FootprintH)) return CommandResult.OutsideBuildZone;
        if (!_zones[player].IsAreaFree(cell, building.FootprintW, building.FootprintH)) return CommandResult.CellOccupied;
        if (state.Gold < state.GetGoldCost(building)) return CommandResult.NotEnoughGold;
        if (state.Special < building.SpecialCost) return CommandResult.NotEnoughSpecialResource;
        return CommandResult.Ok;
    }

    /// <summary>Would this upgrade be accepted at this building right now?</summary>
    public CommandResult CanUpgrade(int player, int buildingId, string upgradeId)
    {
        if (player < 0 || player > 1) return CommandResult.InvalidPlayer;
        if (Phase != MatchPhase.Playing) return CommandResult.RoundNotRunning;
        var upgrade = Data.FindUpgrade(upgradeId);
        if (upgrade == null) return CommandResult.UnknownUpgrade;
        if (!Buildings.TryGet(buildingId, out var building) || !building.IsAlive) return CommandResult.UnknownBuilding;
        if (building.Player != player) return CommandResult.NotYourBuilding;
        if (!Offers(building.Def, upgrade)) return CommandResult.UpgradeNotAvailableHere;
        if (!building.IsComplete) return CommandResult.BuildingNotComplete;
        if (building.ActiveUpgrade != null) return CommandResult.BuildingBusy;
        if (building.GetUpgradeLevel(upgrade) >= upgrade.MaxLevel) return CommandResult.UpgradeAtMaxLevel;
        var state = _players[player];
        UpgradeCost(building, upgrade, out int gold, out int special, out _);
        if (state.Gold < gold) return CommandResult.NotEnoughGold;
        if (state.Special < special) return CommandResult.NotEnoughSpecialResource;
        return CommandResult.Ok;
    }

    private static bool Offers(BuildingDef building, UpgradeDef upgrade)
    {
        var offered = building.Upgrades;
        for (int i = 0; i < offered.Count; i++)
            if (ReferenceEquals(offered[i], upgrade)) return true;
        return false;
    }

    private CommandResult Check(Command command) => command switch
    {
        PlaceBuildingCommand place => CanPlace(place.Player, place.BuildingTypeId, place.Cell),
        UpgradeBuildingCommand upgrade => CanUpgrade(upgrade.Player, upgrade.BuildingId, upgrade.UpgradeId),
        DemolishBuildingCommand demolish => CanDemolish(demolish.Player, demolish.BuildingId),
        UseLastResortCommand resort => CanUseLastResort(resort.Player, resort.X, resort.Y),
        _ => CommandResult.UnknownCommand,
    };

    private CommandResult CheckIds(Command command) => command switch
    {
        PlaceBuildingCommand place => Data.FindBuilding(place.BuildingTypeId) == null ? CommandResult.UnknownBuildingType : CommandResult.Ok,
        UpgradeBuildingCommand upgrade => Data.FindUpgrade(upgrade.UpgradeId) == null ? CommandResult.UnknownUpgrade : CommandResult.Ok,
        DemolishBuildingCommand or UseLastResortCommand => CommandResult.Ok,
        _ => CommandResult.UnknownCommand,
    };

    private void ApplyDueCommands()
    {
        if (_pending.Count == 0) return;
        _due.Clear();
        int write = 0;
        for (int i = 0; i < _pending.Count; i++)
        {
            var command = _pending[i];
            if (command.ApplyTick <= Tick) _due.Add(command);
            else _pending[write++] = command;
        }
        _pending.RemoveRange(write, _pending.Count - write);

        // Fixed order whatever order the commands arrived in: by tick, then player; a player's own commands keep their order.
        for (int i = 1; i < _due.Count; i++)
        {
            var c = _due[i];
            int j = i - 1;
            while (j >= 0 && IsAfter(_due[j], c))
            {
                _due[j + 1] = _due[j];
                j--;
            }
            _due[j + 1] = c;
        }

        for (int i = 0; i < _due.Count; i++) Apply(_due[i]);
        _due.Clear();
    }

    private static bool IsAfter(Command a, Command b)
    {
        int tickA = a.ApplyTick < 0 ? 0 : a.ApplyTick;
        int tickB = b.ApplyTick < 0 ? 0 : b.ApplyTick;
        if (tickA != tickB) return tickA > tickB;
        return a.Player > b.Player;
    }

    private void Apply(Command command)
    {
        var result = Check(command);
        if (result != CommandResult.Ok)
        {
            Events.CommandRejected.Add(new CommandRejectedEvent(command.Player, command, result));
            return;
        }
        switch (command)
        {
            case PlaceBuildingCommand place:
                PlaceBuilding(_players[place.Player], Data.GetBuilding(place.BuildingTypeId), place.Cell);
                break;
            case UpgradeBuildingCommand upgrade:
                StartUpgrade(Buildings.Find(upgrade.BuildingId)!, Data.GetUpgrade(upgrade.UpgradeId));
                break;
            case DemolishBuildingCommand demolish:
                Demolish(Buildings.Find(demolish.BuildingId)!);
                break;
            case UseLastResortCommand resort:
                CallLastResort(_players[resort.Player], resort.X, resort.Y);
                break;
        }
    }

    private void DropCommandsBetweenRounds()
    {
        if (_pending.Count == 0) return;
        foreach (var command in _pending)
            Events.CommandRejected.Add(new CommandRejectedEvent(command.Player, command, CommandResult.RoundNotRunning));
        _pending.Clear();
    }
}
