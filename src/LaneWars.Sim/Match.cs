namespace LaneWars.Sim;

/// <summary>
/// One match: a best-of-N series of rounds between two players. The match is advanced with <see cref="Step"/>,
/// one fixed tick (1/20 s) at a time, and changed only through <see cref="Enqueue"/>. Everything else is
/// read-only state plus the events of the last tick.
/// </summary>
public sealed partial class Match
{
    private readonly PlayerState[] _players;
    private readonly IAiController?[] _controllers = new IAiController?[2];
    private readonly Zone[] _zones;
    private readonly SpatialGrid _grid;
    private readonly SimRng _rng;
    private readonly List<Command> _pending = new();
    private readonly List<Command> _due = new();
    private readonly List<Command> _aiCommands = new();
    private readonly UnitMods[] _baseMods;
    private int _nextId = 1;
    private int _roundWinner = -1;
    private RoundEndReason _roundEndReason;

    public GameData Data { get; }
    public MatchConfig Config { get; }

    /// <summary>Ticks stepped since the match was created. Commands are scheduled against this clock.</summary>
    public int Tick { get; private set; }
    /// <summary>Ticks played in the current round.</summary>
    public int RoundTick { get; private set; }
    /// <summary>Number of the current round, starting at 1.</summary>
    public int Round { get; private set; }
    public MatchPhase Phase { get; private set; }
    /// <summary>Round wins needed to win the match.</summary>
    public int RoundsToWin { get; }
    /// <summary>Winner of the match, −1 while it is undecided.</summary>
    public int Winner { get; private set; } = -1;
    /// <summary>Winner of the most recently finished round, −1 before the first round ended.</summary>
    public int LastRoundWinner { get; private set; } = -1;
    /// <summary>Ticks until the next round starts, while <see cref="Phase"/> is <see cref="MatchPhase.Intermission"/>.</summary>
    public int IntermissionTicksLeft { get; private set; }

    public IReadOnlyList<PlayerState> Players => _players;
    /// <summary>Living units in ascending id order.</summary>
    public EntityList<Unit> Units { get; } = new();
    /// <summary>Standing buildings, castles and construction sites included, in ascending id order.</summary>
    public EntityList<Building> Buildings { get; } = new();
    public EntityList<Projectile> Projectiles { get; } = new();
    /// <summary>What happened in the last tick.</summary>
    public MatchEvents Events { get; } = new();
    /// <summary>Development helpers (stress tests, debug keys). Not for normal play.</summary>
    public MatchDebug Debug { get; }

    /// <summary>Ticks until the next gold payout.</summary>
    public int TicksToNextGoldTick
    {
        get
        {
            int interval = Data.Economy.GoldTickInterval;
            return interval - RoundTick % interval;
        }
    }

    internal SimRng Rng => _rng;

    /// <exception cref="ArgumentException">The config names a race, difficulty or opening that the data does not have.</exception>
    public Match(GameData data, MatchConfig config)
    {
        Data = data ?? throw new ArgumentNullException(nameof(data));
        Config = config ?? throw new ArgumentNullException(nameof(config));
        RoundsToWin = config.RoundsToWin ?? data.Map.RoundsToWin;
        if (RoundsToWin < 1) throw new ArgumentException("RoundsToWin must be at least 1.", nameof(config));

        _rng = new SimRng(config.Seed);
        _baseMods = new UnitMods[data.Units.Count];
        foreach (var unit in data.Units) _baseMods[unit.Index] = MakeMods(unit, 100, 100, 100, 100, 100);
        var map = data.Map;
        _players = new PlayerState[2];
        _zones = new Zone[2];
        var playerConfigs = new[] { config.Player0, config.Player1 };
        for (int p = 0; p < 2; p++)
        {
            var pc = playerConfigs[p] ?? throw new ArgumentException($"Player{p} is not configured.", nameof(config));
            var race = data.FindRace(pc.RaceId) ?? throw new ArgumentException($"Player{p}: unknown race '{pc.RaceId}'.", nameof(config));
            _players[p] = new PlayerState(p, race, data);
            _zones[p] = new Zone(p, map.ZoneCols, map.ZoneRows, map.LaneRowFirst, map.LaneRowLast);
            if (pc.Controller != null)
            {
                _controllers[p] = pc.Controller;
            }
            else if (pc.AiDifficultyId != null)
            {
                var difficulty = data.Ai.FindDifficulty(pc.AiDifficultyId)
                    ?? throw new ArgumentException($"Player{p}: unknown AI difficulty '{pc.AiDifficultyId}'.", nameof(config));
                AiOpeningDef? opening = null;
                if (pc.AiOpeningId != null)
                {
                    opening = data.Ai.FindOpening(pc.AiOpeningId)
                        ?? throw new ArgumentException($"Player{p}: unknown AI opening '{pc.AiOpeningId}'.", nameof(config));
                    if (opening.RaceId != race.Id)
                        throw new ArgumentException($"Player{p}: opening '{opening.Id}' is for race '{opening.RaceId}', not '{race.Id}'.", nameof(config));
                }
                _controllers[p] = new StandardAi(data, difficulty, SimRng.Derive(config.Seed, (ulong)(p + 1)), opening);
            }
        }
        _grid = new SpatialGrid(map.LengthMm, map.WidthMm, map.CellSizeMm);
        foreach (var unit in data.Units) if (unit.RadiusMm > _maxUnitRadius) _maxUnitRadius = unit.RadiusMm;
        Debug = new MatchDebug(this);
        StartRound(1);
    }

    /// <summary>
    /// Advances the match by one tick. Clears <see cref="Events"/> first, so read the events after every step.
    /// </summary>
    public void Step()
    {
        Events.Clear();
        if (Phase == MatchPhase.MatchOver) return;
        Tick++;

        if (Phase == MatchPhase.Intermission)
        {
            DropCommandsBetweenRounds();
            if (--IntermissionTicksLeft <= 0) StartRound(Round + 1);
            return;
        }

        RoundTick++;
        UpdateLastResorts();
        RunControllers();
        ApplyDueCommands();
        PayGold();
        RefreshDirty();
        UpdateBuildings();
        _grid.Build(Units);
        UpdateUnits();
        UpdateProjectiles();
        RemoveDead();
        RefreshDirty();
        CheckRoundEnd();
    }

    private void RunControllers()
    {
        for (int p = 0; p < 2; p++)
        {
            var controller = _controllers[p];
            if (controller == null) continue;
            _aiCommands.Clear();
            controller.Think(this, p, _aiCommands);
            for (int i = 0; i < _aiCommands.Count; i++)
            {
                var command = _aiCommands[i];
                // A controller may only act for its own side.
                if (command.Player == p) _pending.Add(command);
            }
        }
    }

    private void RemoveDead()
    {
        Units.RemoveDead();
        Buildings.RemoveDead();
        Projectiles.RemoveDead();
    }

    /// <summary>Recomputes what depends on the set of buildings: flow fields, supply links, auras, income.</summary>
    private void RefreshDirty()
    {
        for (int p = 0; p < 2; p++)
        {
            if (_zones[p].Dirty) _zones[p].Rebuild(_players[p].Castle);
            if (_players[p].SupportDirty) RefreshSupport(_players[p]);
        }
    }

    private int NextId() => _nextId++;

    /// <summary>
    /// A hash of the complete simulation state. Two matches with the same data, config and commands have the
    /// same checksum after every tick, on every machine.
    /// </summary>
    public ulong Checksum()
    {
        var c = LaneWars.Sim.Checksum.Create();
        c.Add(Tick);
        c.Add(RoundTick);
        c.Add(Round);
        c.Add((int)Phase);
        c.Add(Winner);
        c.Add(IntermissionTicksLeft);
        c.Add(_nextId);
        c.Add(_rng.State);
        foreach (var p in _players)
        {
            c.Add(p.Gold);
            c.Add(p.Income);
            c.Add(p.Special);
            c.Add(p.SpecialCap);
            c.Add(p.RoundsWon);
            c.Add(p.LastResortCharges);
            c.Add(p.LastResortCooldownTicks);
            if (p.PendingLastResort is { } strike)
            {
                c.Add(strike.X);
                c.Add(strike.Y);
                c.Add(strike.ImpactTick);
            }
            foreach (int level in p.UpgradeLevels) c.Add(level);
        }
        foreach (var b in Buildings)
        {
            c.Add(b.Id);
            c.Add(b.Player);
            c.Add(b.Def.Index);
            c.Add(b.Cell.X);
            c.Add(b.Cell.Y);
            c.Add(b.Hp);
            c.Add(b.MaxHp);
            c.Add(b.GoldSpent);
            c.Add(b.IsComplete);
            c.Add(b.BuildProgressTicks);
            c.Add(b.IsLinked);
            c.Add(b.IsBoosted);
            c.Add(b.IsMature);
            c.Add(b.AgeTicks);
            c.Add(b.SpawnPauseTicks);
            c.Add((int)b.SpawnProgress);
            c.Add(b.SpawnRate);
            c.Add(b.ProductionProgress);
            c.Add(b.ActiveUpgrade?.Index ?? -1);
            if (b.Levels != null) foreach (int level in b.Levels) c.Add(level);
            c.Add(b.UpgradeProgressTicks);
            c.Add(b.TargetId);
            c.Add(b.Windup);
            c.Add(b.AttackCooldown);
        }
        foreach (var u in Units)
        {
            c.Add(u.Id);
            c.Add(u.Player);
            c.Add(u.Def.Index);
            c.Add(u.X);
            c.Add(u.Y);
            c.Add(u.Hp);
            c.Add(u.MaxHp);
            c.Add(u.Mods.Damage);
            c.Add(u.Mods.DamageTakenPct);
            c.Add(u.Mods.MoveSpeed);
            c.Add(u.Mods.RangeMm);
            c.Add((int)u.Action);
            c.Add(u.TargetId);
            c.Add(u.Windup);
            c.Add(u.AttackCooldown);
            c.Add(u.LastCombatTick);
            c.Add(u.BlockedTicks);
            c.Add(u.PassThroughTicks);
            c.Add(u.DetourTicks);
            c.Add(u.HoldTargetTicks);
            foreach (int s in u.AbilityState) c.Add(s);
        }
        foreach (var p in Projectiles)
        {
            c.Add(p.Id);
            c.Add(p.X);
            c.Add(p.Y);
            c.Add(p.TargetX);
            c.Add(p.TargetY);
            c.Add(p.TargetId);
            c.Add(p.Damage);
        }
        return c.Value;
    }
}
