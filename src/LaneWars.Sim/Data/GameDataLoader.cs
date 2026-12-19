using System.Text.Json;

namespace LaneWars.Sim;

/// <summary>Turns the JSON files into definitions and reports every problem it finds.</summary>
internal static class GameDataLoader
{
    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static GameData? Load(DataLoadContext ctx, IReadOnlyDictionary<string, string> files)
    {
        var docs = new List<JsonDocument>();
        try
        {
            var roots = new Dictionary<string, JObj>(StringComparer.Ordinal);
            foreach (string name in GameData.FileNames)
            {
                if (!files.TryGetValue(name, out string? text))
                {
                    ctx.Add(name, "(file)", "file is missing");
                    continue;
                }
                try
                {
                    var doc = JsonDocument.Parse(text, JsonOptions);
                    docs.Add(doc);
                    if (doc.RootElement.ValueKind != JsonValueKind.Object) ctx.Add(name, "(root)", "must be a JSON object");
                    else roots[name] = new JObj(ctx, name, "", doc.RootElement);
                }
                catch (JsonException e)
                {
                    ctx.Add(name, "(file)", $"not valid JSON: {e.Message}");
                }
            }
            if (roots.Count != GameData.FileNames.Count) return null;

            var combat = ReadCombat(roots["combat.json"]);
            var economy = ReadEconomy(roots["economy.json"]);
            var map = ReadMap(roots["map.json"]);
            var units = ReadUnits(roots["units.json"], combat, economy, map);
            var buildings = ReadBuildings(roots["buildings.json"], combat, economy, map, units);
            var upgrades = ReadUpgrades(roots["upgrades.json"], units, buildings);
            var races = ReadRaces(roots["races.json"], units, buildings, upgrades, map);
            var ai = ReadAi(roots["ai.json"], races, buildings, map);

            var data = new GameData
            {
                Combat = combat,
                Economy = economy,
                Map = map,
                Ai = ai,
                Races = races,
                Units = units,
                Buildings = buildings,
                Upgrades = upgrades,
            };
            data.BuildIndex();
            return data;
        }
        finally
        {
            foreach (var d in docs) d.Dispose();
        }
    }

    private static CombatDef ReadCombat(JObj o)
    {
        var attackTypes = o.Strs("attackTypes");
        var armorTypes = o.Strs("armorTypes");
        CheckIdList(o, "attackTypes", attackTypes);
        CheckIdList(o, "armorTypes", armorTypes);
        int minimumDamage = o.IntOr("minimumDamage", 1, 0);
        var matrix = new int[Math.Max(1, attackTypes.Count * armorTypes.Count)];
        Array.Fill(matrix, 100);
        var m = o.Obj("matrix", required: true);
        if (m != null)
        {
            for (int a = 0; a < attackTypes.Count; a++)
            {
                var row = m.Obj(attackTypes[a], required: true);
                if (row == null) continue;
                for (int d = 0; d < armorTypes.Count; d++)
                    matrix[a * armorTypes.Count + d] = row.Int(armorTypes[d], 0, 1000);
                row.Done();
            }
            m.Done();
        }
        o.Done();
        return new CombatDef(attackTypes, armorTypes, matrix, minimumDamage);
    }

    private static void CheckIdList(JObj o, string name, List<string> ids)
    {
        if (ids.Count == 0) o.Problem(name, "must not be empty");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            if (!JObj.IsSnakeCase(id)) o.Problem(name, $"'{id}' must be snake_case");
            if (!seen.Add(id)) o.Problem(name, $"'{id}' is listed twice");
        }
    }

    private static EconomyDef ReadEconomy(JObj o)
    {
        int startingGold = o.Int("startingGold", 0);
        int baseIncome = o.Int("baseIncome", 0);
        int goldTick = o.Ticks("goldTickMs", 1);
        var incomeByTier = o.Ints("incomeByTier", min: 0);
        var bountyByTier = o.Ints("unitBountyByTier", min: 0);
        if (incomeByTier.Count == 0) o.Problem("incomeByTier", "needs one entry per tier");
        if (bountyByTier.Count != incomeByTier.Count) o.Problem("unitBountyByTier", $"needs {incomeByTier.Count} entries, one per tier, like incomeByTier");
        int buildingBountyPct = o.Int("buildingBountyPct", 0, 100);
        bool buildingKills = o.BoolOr("buildingKillsPayBounty", true);
        int refund = 0, constructionRefund = 0, specialRefund = 0;
        var demolish = o.Obj("demolish", required: true);
        if (demolish != null)
        {
            refund = demolish.Int("refundPct", 0, 100);
            constructionRefund = demolish.Int("constructionRefundPct", 0, 100);
            specialRefund = demolish.Int("specialRefundPct", 0, 100);
            demolish.Done();
        }
        o.Done();
        return new EconomyDef(startingGold, baseIncome, goldTick, incomeByTier.ToArray(), bountyByTier.ToArray(), buildingBountyPct, buildingKills)
        {
            DemolishRefundPct = refund,
            DemolishConstructionRefundPct = constructionRefund,
            DemolishSpecialRefundPct = specialRefund,
        };
    }

    private static MapDef ReadMap(JObj o)
    {
        int cell = o.Int("cellSizeMm", 500);
        int cols = o.Int("zoneCols", 4, 64);
        int rows = o.Int("zoneRows", 4, 64);
        int lane = o.Int("laneLengthMm", cell);
        var castleCell = ReadCell(o.Obj("castleCell", required: true));
        var match = o.Obj("match", required: true);
        int roundsToWin = 1, intermission = 1, timeLimit = 0;
        if (match != null)
        {
            roundsToWin = match.Int("roundsToWin", 1, 9);
            intermission = match.Ticks("intermissionMs", 1);
            timeLimit = match.Ticks("roundTimeLimitMs");
            match.Done();
        }
        int startHp = o.Int("constructionStartHpPct", 1, 100);
        var steering = o.Obj("steering", required: true);
        int retarget = 5, separation = 50, allySeparation = 50, allySidestep = 50, stuck = 20, pass = 30, jitter = 0, timeJitter = 0, laneHalfWidth = 0, laneDrift = 0, meetHalfWidth = 0, meetDrift = 0;
        if (steering != null)
        {
            retarget = steering.Ticks("retargetMs", 1);
            separation = steering.Int("separationPct", 0, 200);
            allySeparation = steering.Int("allySeparationPct", 0, 200);
            allySidestep = steering.Int("allySidestepPct", 0, 100);
            stuck = steering.Ticks("stuckMs", 1);
            pass = steering.Ticks("passThroughMs", 1);
            jitter = steering.Int("spawnJitterMm", 0, cell / 2);
            timeJitter = steering.IntOr("spawnTimeJitterPct", 0, 0, 50);
            laneHalfWidth = steering.IntOr("laneHalfWidthMm", 0, 0);
            laneDrift = steering.IntOr("laneDriftPct", 33, 1, 400);
            meetHalfWidth = steering.IntOr("laneMeetHalfWidthMm", laneHalfWidth, 0, Math.Max(0, laneHalfWidth));
            meetDrift = steering.IntOr("laneMeetDriftPct", 0, 0, 400);
            steering.Done();
        }
        var lastResort = new LastResortDef();
        var resort = o.Obj("lastResort", required: true);
        if (resort != null)
        {
            string per = resort.Str("chargesPer");
            if (per != "round" && per != "match") resort.Problem("chargesPer", "must be \"round\" or \"match\"");
            lastResort = new LastResortDef
            {
                Charges = resort.Int("charges", 0, 99),
                ChargesPerMatch = per == "match",
                CooldownTicks = resort.Ticks("cooldownMs"),
                WarningTicks = resort.Ticks("warningMs", 1),
                RadiusMm = resort.Int("radiusMm", 1),
                SpareFromTier = resort.IntOr("spareFromTier", 0, 0),
                SparedDamagePct = resort.IntOr("sparedDamagePct", 100, 0, 100),
            };
            resort.Done();
        }
        o.Done();
        return new MapDef
        {
            LastResort = lastResort,
            CellSizeMm = cell,
            ZoneCols = cols,
            ZoneRows = rows,
            LaneLengthMm = lane,
            CastleCell = castleCell,
            RoundsToWin = roundsToWin,
            IntermissionTicks = intermission,
            RoundTimeLimitTicks = timeLimit,
            ConstructionStartHpPct = startHp,
            RetargetTicks = retarget,
            SeparationPct = separation,
            AllySeparationPct = allySeparation,
            AllySidestepPct = allySidestep,
            StuckTicks = stuck,
            PassThroughTicks = pass,
            SpawnJitterMm = jitter,
            SpawnTimeJitterPct = timeJitter,
            LaneHalfWidthMm = laneHalfWidth,
            LaneDriftPct = laneDrift,
            LaneMeetHalfWidthMm = meetHalfWidth,
            LaneMeetDriftPct = meetDrift,
        };
    }

    private static Cell ReadCell(JObj? o)
    {
        if (o == null) return default;
        var cell = new Cell(o.Int("x", 0), o.Int("y", 0));
        o.Done();
        return cell;
    }

    private static AttackDef? ReadAttack(JObj? o, CombatDef combat)
    {
        if (o == null) return null;
        string typeId = o.Str("type");
        int type = combat.AttackTypeIndex(typeId);
        if (type < 0)
        {
            o.Problem("type", $"unknown attack type '{typeId}'");
            type = 0;
        }
        int damage = o.Int("damage", 1);
        int interval = o.Ticks("intervalMs", 1);
        int windup = o.TicksOr("windupMs", 0);
        if (windup >= interval) o.Problem("windupMs", "must be shorter than intervalMs");
        int range = o.Int("rangeMm", 0);
        int rangeVsBuildings = o.IntOr("rangeVsBuildingsMm", range, 0);
        int minRange = o.IntOr("minRangeMm", 0, 0);
        if (minRange > 0 && minRange >= range) o.Problem("minRangeMm", "must be smaller than rangeMm");
        int splashRadius = o.IntOr("splashRadiusMm", 0, 0);
        int splashPct = o.IntOr("splashPct", 100, 0, 100);
        string targetsText = o.StrOr("targets", "all");
        TargetFilter targets = TargetFilter.All;
        switch (targetsText)
        {
            case "all": break;
            case "units": targets = TargetFilter.UnitsOnly; break;
            case "buildings": targets = TargetFilter.BuildingsOnly; break;
            default: o.Problem("targets", $"must be 'all', 'units' or 'buildings', is '{targetsText}'"); break;
        }
        bool prefersBuildings = o.BoolOr("prefersBuildings", false);
        ProjectileDef? projectile = null;
        var p = o.Obj("projectile");
        if (p != null)
        {
            projectile = new ProjectileDef
            {
                Id = p.Id(),
                Speed = p.Speed("speedMmPerSec", SimTime.TicksPerSecond),
                Homing = p.BoolOr("homing", true),
                ArcHeightMm = p.IntOr("arcHeightMm", 0, 0),
            };
            if (!projectile.Homing && splashRadius <= 0)
                p.Problem("homing", "a projectile that does not home needs attack.splashRadiusMm, or it could never hit");
            p.Done();
        }
        o.Done();
        return new AttackDef
        {
            AttackType = type,
            AttackTypeId = typeId,
            Damage = damage,
            IntervalTicks = interval,
            WindupTicks = windup,
            RangeMm = range,
            RangeVsBuildingsMm = rangeVsBuildings,
            MinRangeMm = minRange,
            SplashRadiusMm = splashRadius,
            SplashPct = splashPct,
            Targets = targets,
            PrefersBuildings = prefersBuildings,
            Projectile = projectile,
        };
    }

    private static int ReadArmor(JObj o, CombatDef combat, out string id)
    {
        id = o.Str("armor");
        int armor = combat.ArmorTypeIndex(id);
        if (armor < 0)
        {
            o.Problem("armor", $"unknown armor type '{id}'");
            armor = 0;
        }
        return armor;
    }

    private static List<UnitDef> ReadUnits(JObj root, CombatDef combat, EconomyDef economy, MapDef map)
    {
        var list = new List<UnitDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in root.Objs("units"))
        {
            string id = o.Id();
            if (!seen.Add(id)) o.Problem("id", $"duplicate unit id '{id}'");
            int tier = o.Int("tier", 1, economy.MaxTier);
            int armor = ReadArmor(o, combat, out string armorId);
            var abilities = new List<AbilityDef>();
            foreach (var a in o.Objs("abilities", required: false))
            {
                var ability = AbilityFactory.Create(a, combat);
                if (ability != null) abilities.Add(ability);
            }
            var def = new UnitDef
            {
                Id = id,
                Index = list.Count,
                Name = o.Str("name"),
                RaceId = o.Id("race"),
                Tier = tier,
                Hp = o.Int("hp", 1),
                ArmorType = armor,
                ArmorTypeId = armorId,
                MoveSpeed = o.Speed("moveSpeedMmPerSec"),
                RadiusMm = o.Int("radiusMm", 50, map.CellSizeMm),
                AcquisitionRangeMm = o.Int("acquisitionRangeMm", 0),
                Attack = ReadAttack(o.Obj("attack"), combat),
                Tags = o.Strs("tags", required: false),
                Abilities = abilities,
                AbilityArray = abilities.ToArray(),
                Bounty = o.IntOr("bounty", economy.UnitBountyForTier(tier), 0),
            };
            if (def.Attack != null)
            {
                int reach = Math.Max(def.Attack.RangeMm, def.Attack.Targets == TargetFilter.UnitsOnly ? 0 : def.Attack.RangeVsBuildingsMm);
                if (def.AcquisitionRangeMm < reach)
                    o.Problem("acquisitionRangeMm", $"must be at least the attack range ({reach}), or the unit would never use its full range");
            }
            o.Done();
            list.Add(def);
        }
        root.Done();
        return list;
    }

    private static List<BuildingDef> ReadBuildings(JObj root, CombatDef combat, EconomyDef economy, MapDef map, List<UnitDef> units)
    {
        var list = new List<BuildingDef>();
        var objs = root.Objs("buildings");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in objs)
        {
            string id = o.Id();
            if (!seen.Add(id)) o.Problem("id", $"duplicate building id '{id}'");
            string categoryText = o.Str("category");
            BuildingCategory category = BuildingCategory.Support;
            switch (categoryText)
            {
                case "military": category = BuildingCategory.Military; break;
                case "economy": category = BuildingCategory.Economy; break;
                case "support": category = BuildingCategory.Support; break;
                case "castle": category = BuildingCategory.Castle; break;
                default: o.Problem("category", $"must be 'military', 'economy', 'support' or 'castle', is '{categoryText}'"); break;
            }
            bool isCastle = category == BuildingCategory.Castle;
            int tier = isCastle ? o.IntOr("tier", 0, 0, economy.MaxTier) : o.Int("tier", 1, economy.MaxTier);
            int armor = ReadArmor(o, combat, out string armorId);
            string raceId = o.Id("race");

            int gold = 0, special = 0, goldIncrease = 0;
            var cost = o.Obj("cost", required: !isCastle);
            if (cost != null)
            {
                gold = cost.Int("gold", 0);
                special = cost.IntOr("special", 0, 0);
                goldIncrease = cost.IntOr("goldIncreasePerOwned", 0, 0);
                cost.Done();
            }

            int w = 1, h = 1;
            var footprint = o.Obj("footprint", required: true);
            if (footprint != null)
            {
                w = footprint.Int("w", 1, map.ZoneCols);
                h = footprint.Int("h", 1, map.ZoneRows);
                footprint.Done();
            }

            UnitDef? spawns = null;
            int spawnInterval = 0;
            string? spawnsId = null;
            var spawn = o.Obj("spawns", required: category == BuildingCategory.Military);
            if (spawn != null)
            {
                spawnsId = spawn.Id("unit");
                spawns = units.Find(u => u.Id == spawnsId);
                if (spawns == null) spawn.Problem("unit", $"unknown unit '{spawnsId}'");
                else if (spawns.RaceId != raceId) spawn.Problem("unit", $"unit '{spawnsId}' belongs to race '{spawns.RaceId}', the building to '{raceId}'");
                spawnInterval = spawn.Ticks("intervalMs", 1);
                spawn.Done();
            }

            ProductionDef? produces = null;
            var prod = o.Obj("produces");
            if (prod != null)
            {
                produces = new ProductionDef
                {
                    Amount = prod.Int("amount", 1),
                    IntervalTicks = prod.Ticks("intervalMs", 1),
                    StorageCap = prod.IntOr("storageCap", 0, 0),
                    RequiresMature = prod.BoolOr("requiresMature", false),
                };
                prod.Done();
            }

            LinkDef? link = null;
            string? linkRequires = null;
            var linkObj = o.Obj("link");
            if (linkObj != null)
            {
                linkRequires = linkObj.Id("requires");
                link = new LinkDef { RangeMm = linkObj.Int("rangeMm", 1) };
                linkObj.Done();
            }

            AuraDef? aura = null;
            var auraObj = o.Obj("aura");
            if (auraObj != null)
            {
                string affects = auraObj.StrOr("affects", "military");
                if (affects != "military" && affects != "all") auraObj.Problem("affects", $"must be 'military' or 'all', is '{affects}'");
                aura = new AuraDef
                {
                    RadiusMm = auraObj.Int("radiusMm", 1),
                    SpawnSpeedPct = auraObj.Int("spawnSpeedPct", 1, 1000),
                    Affects = affects == "all" ? AuraTargets.All : AuraTargets.Military,
                };
                auraObj.Done();
            }

            var attack = ReadAttack(o.Obj("attack"), combat);
            if (attack != null)
            {
                if (attack.IsMelee) o.Problem("attack.projectile", "a building's attack needs a projectile");
                if (attack.Targets == TargetFilter.BuildingsOnly) o.Problem("attack.targets", "buildings can only attack units");
            }

            var def = new BuildingDef
            {
                Id = id,
                Index = list.Count,
                Name = o.Str("name"),
                RaceId = raceId,
                Tier = tier,
                Category = category,
                GoldCost = gold,
                SpecialCost = special,
                GoldCostIncreasePerOwned = goldIncrease,
                BuildTicks = isCastle ? o.TicksOr("buildTimeMs", 0) : o.Ticks("buildTimeMs"),
                Hp = o.Int("hp", 1),
                ArmorType = armor,
                ArmorTypeId = armorId,
                FootprintW = w,
                FootprintH = h,
                Spawns = spawns,
                SpawnsId = spawnsId,
                SpawnIntervalTicks = spawnInterval,
                Income = o.IntOr("income", economy.IncomeForTier(tier), 0),
                Produces = produces,
                Link = link,
                LinkRequiresId = linkRequires,
                Aura = aura,
                Attack = attack,
                Placeable = o.BoolOr("placeable", !isCastle),
                Bounty = o.IntOr("bounty", IntMath.Pct(gold, economy.BuildingBountyPct), 0),
            };
            if (isCastle && def.Placeable) o.Problem("placeable", "a castle cannot be placeable");
            o.Done();
            list.Add(def);
        }
        root.Done();

        // Resolve references between buildings.
        for (int i = 0; i < list.Count; i++)
        {
            var def = list[i];
            if (def.Spawns != null && def.Spawns.SpawnedBy == null) def.Spawns.SpawnedBy = def;
            if (def.Link == null) continue;
            var required = list.Find(b => b.Id == def.LinkRequiresId);
            if (required == null) objs[i].Problem("link.requires", $"unknown building '{def.LinkRequiresId}'");
            else if (required.RaceId != def.RaceId) objs[i].Problem("link.requires", $"'{required.Id}' belongs to another race");
            else def.Link.Requires = required;
        }
        // A chain of links must end somewhere.
        for (int i = 0; i < list.Count; i++)
        {
            var current = list[i];
            int steps = 0;
            while (current.Link != null && current.Link.Requires != null! && steps <= list.Count)
            {
                current = current.Link.Requires;
                steps++;
            }
            if (steps > list.Count) objs[i].Problem("link.requires", "the chain of links loops back on itself");
        }
        return list;
    }

    private static List<UpgradeDef> ReadUpgrades(JObj root, List<UnitDef> units, List<BuildingDef> buildings)
    {
        var list = new List<UpgradeDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in root.Objs("upgrades"))
        {
            string id = o.Id();
            if (!seen.Add(id)) o.Problem("id", $"duplicate upgrade id '{id}'");
            string kindText = o.Str("kind");
            if (kindText != "morph" && kindText != "track")
                o.Problem("kind", $"must be 'morph' or 'track', is '{kindText}' (player-wide research no longer exists: every upgrade belongs to one building)");
            var kind = kindText == "morph" ? UpgradeKind.Morph : UpgradeKind.Track;
            string raceId = o.Id("race");

            var at = new List<BuildingDef>();
            BuildingDef? morphTo = null;
            string trackId = "";
            var levels = new List<UpgradeLevelDef>();
            if (kind == UpgradeKind.Morph)
            {
                string atId = o.Id("at");
                var from = buildings.Find(b => b.Id == atId);
                if (from == null) o.Problem("at", $"unknown building '{atId}'");
                else if (from.RaceId != raceId) o.Problem("at", $"building '{atId}' belongs to race '{from.RaceId}', the upgrade to '{raceId}'");
                else at.Add(from);

                string toId = o.Id("morphTo");
                morphTo = buildings.Find(b => b.Id == toId);
                if (morphTo == null) o.Problem("morphTo", $"unknown building '{toId}'");
                else if (from != null && (morphTo.FootprintW != from.FootprintW || morphTo.FootprintH != from.FootprintH))
                    o.Problem("morphTo", $"'{toId}' must have the same footprint as '{atId}'");
                else if (morphTo.RaceId != raceId) o.Problem("morphTo", $"building '{toId}' belongs to another race");
                else if (morphTo.Placeable) o.Problem("morphTo", $"'{toId}' must not be placeable: it only exists as an upgrade");

                int gold = 0, special = 0;
                var cost = o.Obj("cost", required: true);
                if (cost != null)
                {
                    gold = cost.Int("gold", 0);
                    special = cost.IntOr("special", 0, 0);
                    cost.Done();
                }
                levels.Add(new UpgradeLevelDef { GoldCost = gold, SpecialCost = special, Ticks = o.Ticks("timeMs") });
            }
            else
            {
                trackId = o.Id("track");
                var atIds = o.Strs("atBuildings");
                if (atIds.Count == 0) o.Problem("atBuildings", "needs at least one building");
                foreach (string atId in atIds)
                {
                    var from = buildings.Find(b => b.Id == atId);
                    if (from == null) o.Problem("atBuildings", $"unknown building '{atId}'");
                    else if (from.RaceId != raceId) o.Problem("atBuildings", $"building '{atId}' belongs to race '{from.RaceId}', the upgrade to '{raceId}'");
                    else if (at.Contains(from)) o.Problem("atBuildings", $"'{atId}' is listed twice");
                    else at.Add(from);
                }
                int ticks = o.Ticks("timeMs");
                foreach (var l in o.Objs("levels"))
                {
                    var level = new UpgradeLevelDef
                    {
                        GoldCost = l.IntOr("gold", 0, 0),
                        GoldCostPct = l.IntOr("costPct", 0, 0, 1000),
                        SpecialCost = l.IntOr("special", 0, 0),
                        Ticks = ticks,
                    };
                    if (level.GoldCost == 0 && level.GoldCostPct == 0) l.ProblemHere("a level needs a price: 'gold', 'costPct' (percent of the building's price) or both");
                    l.Done();
                    levels.Add(level);
                }
                if (levels.Count == 0) o.Problem("levels", "needs at least one level");
                if (levels.Count > 10) o.Problem("levels", "at most 10 levels");
            }

            var effects = new List<UpgradeEffect>();
            foreach (var e in o.Objs("effects", required: kind == UpgradeKind.Track))
            {
                string target = e.Str("target");
                string statText = e.Str("stat");
                UpgradeStat stat = UpgradeStat.HpPct;
                switch (statText)
                {
                    case "hpPct": stat = UpgradeStat.HpPct; break;
                    case "damagePct": stat = UpgradeStat.DamagePct; break;
                    case "damageTakenPct": stat = UpgradeStat.DamageTakenPct; break;
                    case "moveSpeedPct": stat = UpgradeStat.MoveSpeedPct; break;
                    case "rangePct": stat = UpgradeStat.RangePct; break;
                    case "spawnSpeedPct": stat = UpgradeStat.SpawnSpeedPct; break;
                    default: e.Problem("stat", $"must be hpPct, damagePct, damageTakenPct, moveSpeedPct, rangePct or spawnSpeedPct, is '{statText}'"); break;
                }
                bool spawned = target == "spawned_units";
                bool self = target == "building";
                if (!spawned && !self)
                    e.Problem("target", $"must be 'spawned_units' (the units this building spawns) or 'building' (the building itself), is '{target}'");
                if (self && (stat == UpgradeStat.MoveSpeedPct || stat == UpgradeStat.RangePct))
                    e.Problem("stat", $"'{statText}' only works on spawned units");
                if (spawned && stat == UpgradeStat.SpawnSpeedPct)
                    e.Problem("stat", "'spawnSpeedPct' belongs to the building: use target 'building'");
                if (spawned || stat == UpgradeStat.SpawnSpeedPct)
                {
                    foreach (var b in at)
                        if (b.SpawnsId == null) e.Problem("target", $"'{b.Id}' spawns no units, so this effect would do nothing there");
                }
                int value = e.Int("value", -90, 1000);
                if (value == 0) e.Problem("value", "must not be 0");
                e.Done();
                effects.Add(new UpgradeEffect { SpawnedUnits = spawned, ThisBuilding = self, Stat = stat, Value = value });
            }
            if (kind == UpgradeKind.Morph && effects.Count > 0) o.Problem("effects", "a morph has no effects; the new building type carries the stats");

            var first = levels.Count > 0 ? levels[0] : new UpgradeLevelDef();
            var def = new UpgradeDef
            {
                Id = id,
                Index = list.Count,
                Name = o.Str("name"),
                RaceId = raceId,
                Kind = kind,
                At = at.Count > 0 ? at[0] : (buildings.Count > 0 ? buildings[0] : null!),
                AtBuildings = at,
                MorphTo = morphTo,
                TrackId = trackId,
                Levels = levels,
                GoldCost = first.GoldCost,
                SpecialCost = first.SpecialCost,
                Ticks = first.Ticks,
                MaxLevel = Math.Max(1, levels.Count),
                Effects = effects,
            };
            o.Done();
            list.Add(def);
        }
        root.Done();

        // A building that is the result of a morph descends from the building the morph starts at, and keeps the
        // tracks of the building it was placed as. A building reached by two different morphs would be ambiguous.
        foreach (var b in buildings) b.BaseBuilding = b;
        var morphs = list.Where(u => u.Kind == UpgradeKind.Morph && u.MorphTo != null && u.AtBuildings.Count > 0).ToList();
        for (int pass = 0; pass <= morphs.Count; pass++)
        {
            bool changed = false;
            foreach (var m in morphs)
            {
                var root0 = m.At.BaseBuilding;
                if (ReferenceEquals(m.MorphTo!.BaseBuilding, root0)) continue;
                m.MorphTo.BaseBuilding = root0;
                changed = true;
            }
            if (!changed) break;
            if (pass == morphs.Count) root.Problem("upgrades", "the morphs form a loop");
        }
        foreach (var b in buildings)
        {
            var own = list.Where(u => u.Kind == UpgradeKind.Morph ? ReferenceEquals(u.At, b) : u.AtBuildings.Contains(b.BaseBuilding)).ToArray();
            if (own.Length > 0) b.Upgrades = own;
            foreach (string track in own.Where(u => u.Kind == UpgradeKind.Track).GroupBy(u => u.TrackId).Where(g => g.Count() > 1).Select(g => g.Key))
                root.Problem("upgrades", $"building '{b.Id}' is offered two upgrades of track '{track}'");
        }
        return list;
    }

    private static List<RaceDef> ReadRaces(JObj root, List<UnitDef> units, List<BuildingDef> buildings, List<UpgradeDef> upgrades, MapDef map)
    {
        var list = new List<RaceDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in root.Objs("races"))
        {
            string id = o.Id();
            if (!seen.Add(id)) o.Problem("id", $"duplicate race id '{id}'");
            string castleId = o.Id("castle");
            var castle = buildings.Find(b => b.Id == castleId);
            if (castle == null) o.Problem("castle", $"unknown building '{castleId}'");
            else
            {
                if (castle.Category != BuildingCategory.Castle) o.Problem("castle", $"building '{castleId}' must have category 'castle'");
                if (castle.RaceId != id) o.Problem("castle", $"building '{castleId}' belongs to race '{castle.RaceId}'");
                if (!map.IsCellInZone(map.CastleCell, castle.FootprintW, castle.FootprintH))
                    o.Problem("castle", $"the castle's footprint {castle.FootprintW}x{castle.FootprintH} does not fit at map.json castleCell {map.CastleCell}");
            }

            string resourceId = "", resourceName = "";
            int resourceCap = 0;
            var resource = o.Obj("specialResource", required: true);
            if (resource != null)
            {
                resourceId = resource.Id();
                resourceName = resource.Str("name");
                resourceCap = resource.IntOr("cap", 0, 0);
                resource.Done();
            }

            string resortId = "", resortName = "";
            var resortObj = o.Obj("lastResort", required: true);
            if (resortObj != null)
            {
                resortId = resortObj.Id();
                resortName = resortObj.Str("name");
                resortObj.Done();
            }

            GrowthDef? growth = null;
            var g = o.Obj("growth");
            if (g != null)
            {
                growth = new GrowthDef
                {
                    MatureAfterTicks = g.Ticks("matureAfterMs", 1),
                    YoungIntervalPct = g.Int("youngIntervalPct", 1, 1000),
                    MatureSpeedPct = g.Int("matureSpeedPct", 1, 1000),
                };
                g.Done();
            }

            var race = new RaceDef
            {
                Id = id,
                Index = list.Count,
                Name = o.Str("name"),
                SpecialResourceId = resourceId,
                SpecialResourceName = resourceName,
                SpecialResourceCap = resourceCap,
                LastResortId = resortId,
                LastResortName = resortName,
                Growth = growth,
            };
            if (castle != null) race.Castle = castle;
            race.Buildings = buildings.Where(b => b.RaceId == id).ToArray();
            race.BuildMenu = race.Buildings.Where(b => b.Placeable).ToArray();
            race.Units = units.Where(u => u.RaceId == id).ToArray();
            race.Upgrades = upgrades.Where(u => u.RaceId == id).ToArray();
            if (race.BuildMenu.Count == 0) o.ProblemHere("the race has no placeable buildings in buildings.json");
            o.Done();
            list.Add(race);
        }
        if (list.Count == 0) root.Problem("races", "at least one race is needed");
        root.Done();

        foreach (var u in units)
            if (!seen.Contains(u.RaceId)) root.Problem("races", $"unit '{u.Id}' in units.json names the unknown race '{u.RaceId}'");
        foreach (var b in buildings)
            if (!seen.Contains(b.RaceId)) root.Problem("races", $"building '{b.Id}' in buildings.json names the unknown race '{b.RaceId}'");
        foreach (var u in upgrades)
            if (!seen.Contains(u.RaceId)) root.Problem("races", $"upgrade '{u.Id}' in upgrades.json names the unknown race '{u.RaceId}'");
        return list;
    }

    private static AiDef ReadAi(JObj root, List<RaceDef> races, List<BuildingDef> buildings, MapDef map)
    {
        var corridorRows = new List<int>();
        int economyColumn = 0, supportColumn = 0, militaryColumn = 0;
        int columnWeight = 0, jitter = 0, supplierScore = 0, inAuraScore = 0, coversSpawnerScore = 0;
        var placement = root.Obj("placement", required: true);
        if (placement != null)
        {
            corridorRows = placement.Ints("corridorRows", min: 0);
            foreach (int row in corridorRows)
                if (row >= map.ZoneRows) placement.Problem("corridorRows", $"row {row} is outside the build zone (0-{map.ZoneRows - 1})");
            economyColumn = placement.Int("economyColumn", 0, map.ZoneCols - 1);
            supportColumn = placement.Int("supportColumn", 0, map.ZoneCols - 1);
            militaryColumn = placement.Int("militaryColumn", 0, map.ZoneCols - 1);
            columnWeight = placement.Int("columnWeight", 0);
            jitter = placement.Int("jitter", 1);
            supplierScore = placement.Int("supplierScore", 0);
            inAuraScore = placement.Int("inAuraScore", 0);
            coversSpawnerScore = placement.Int("coversSpawnerScore", 0);
            placement.Done();
        }

        var openings = new List<AiOpeningDef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in root.Objs("openings"))
        {
            string id = o.Id();
            if (!seen.Add(id)) o.Problem("id", $"duplicate opening id '{id}'");
            string raceId = o.Id("race");
            var race = races.Find(r => r.Id == raceId);
            if (race == null) o.Problem("race", $"unknown race '{raceId}'");
            var build = new List<BuildingDef>();
            foreach (string buildingId in o.Strs("build"))
            {
                var b = buildings.Find(x => x.Id == buildingId);
                if (b == null) o.Problem("build", $"unknown building '{buildingId}'");
                else if (!b.Placeable || b.RaceId != raceId) o.Problem("build", $"'{buildingId}' is not a placeable building of race '{raceId}'");
                else build.Add(b);
            }
            openings.Add(new AiOpeningDef { Id = id, Name = o.Str("name"), RaceId = raceId, Build = build });
            o.Done();
        }

        var difficulties = new List<AiDifficultyDef>();
        var seenDifficulty = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in root.Objs("difficulties"))
        {
            string id = o.Id();
            if (!seenDifficulty.Add(id)) o.Problem("id", $"duplicate difficulty id '{id}'");
            var picks = new List<(string, int)>();
            foreach (var p in o.Objs("openings", required: false))
            {
                string openingId = p.Id();
                if (!seen.Contains(openingId)) p.Problem("id", $"unknown opening '{openingId}'");
                picks.Add((openingId, p.Int("weight", 1)));
                p.Done();
            }
            difficulties.Add(AiDifficultyDef.Read(o, id, picks));
            o.Done();
        }
        if (difficulties.Count == 0) root.Problem("difficulties", "at least one difficulty is needed");

        var scoresObj = root.Obj("scores", required: true);
        var scores = scoresObj == null ? null : AiScoresDef.Read(scoresObj);
        scoresObj?.Done();
        var rulesObj = root.Obj("rules", required: true);
        var rules = rulesObj == null ? null : AiRulesDef.Read(rulesObj);
        rulesObj?.Done();

        var counters = new List<AiCounterTable>();
        foreach (var o in root.Objs("counters", required: false))
        {
            string raceId = o.Id("race");
            string againstId = o.Id("against");
            if (races.Find(r => r.Id == raceId) == null) o.Problem("race", $"unknown race '{raceId}'");
            if (races.Find(r => r.Id == againstId) == null) o.Problem("against", $"unknown race '{againstId}'");
            if (counters.Exists(t => t.RaceId == raceId && t.AgainstId == againstId)) o.Problem("against", $"second table of '{raceId}' against '{againstId}'");
            var rows = new List<AiCounterTable.Row>();
            var responses = o.Obj("responses", required: true);
            if (responses != null)
            {
                foreach (string enemy in responses.Keys())
                {
                    rows.Add(new AiCounterTable.Row
                    {
                        Enemy = ReadRotation(responses, enemy, enemy, againstId, buildings),
                        Build = ReadRotation(responses, enemy, responses.Str(enemy), raceId, buildings),
                    });
                }
                responses.Done();
            }
            counters.Add(new AiCounterTable
            {
                RaceId = raceId,
                AgainstId = againstId,
                Default = ReadRotation(o, "default", o.Str("default"), raceId, buildings),
                Rows = rows,
            });
            o.Done();
        }
        root.Done();

        return new AiDef
        {
            Difficulties = difficulties,
            Openings = openings,
            CorridorRows = corridorRows,
            EconomyColumn = economyColumn,
            SupportColumn = supportColumn,
            MilitaryColumn = militaryColumn,
            ColumnWeight = columnWeight,
            PlacementJitter = jitter,
            SupplierScore = supplierScore,
            InAuraScore = inAuraScore,
            CoversSpawnerScore = coversSpawnerScore,
            Scores = scores!,
            Rules = rules!,
            Counters = counters,
        };
    }

    /// <summary>A rotation of military buildings written as ids joined by '+', e.g. "barracks+archery_range".</summary>
    private static (BuildingDef, int)[] ReadRotation(JObj o, string field, string text, string raceId, List<BuildingDef> buildings)
    {
        var list = new List<(BuildingDef Building, int Share)>();
        string[] ids = text.Split('+');
        if (text.Length == 0 || ids.Length > AiCounterTable.MaxRotation)
        {
            o.Problem(field, $"'{text}' must name 1 to {AiCounterTable.MaxRotation} buildings joined by '+'");
            return list.ToArray();
        }
        foreach (string id in ids)
        {
            var b = buildings.Find(x => x.Id == id);
            if (b == null || !b.Placeable || b.RaceId != raceId || b.SpawnsId == null)
            {
                o.Problem(field, $"'{id}' is not a unit-producing building of race '{raceId}'");
                continue;
            }
            int at = list.FindIndex(e => ReferenceEquals(e.Building, b));
            int share = AiCounterTable.ShareUnit / ids.Length;
            if (at < 0) list.Add((b, share));
            else list[at] = (b, list[at].Share + share);
        }
        return list.ToArray();
    }
}
