"""Which sound belongs to which unit, building and simulation event.

This is the audio side's proposal for the client's event -> sound table; it is copied into
game/assets/audio/manifest.json so the client can read it instead of hard-coding ids.
Unit and building ids are the fixed ids from docs/ARCHITECTURE.md section 4."""

# material = what the entity sounds like WHEN IT IS HIT (selects the impact sound).
# attack   = played at AttackStarted (melee) or ProjectileFired (ranged).
# impact   = how to pick the sound at DamageDealt / ProjectileHit caused by this unit:
#            "melee"/"arrow" look up IMPACTS[kind][target material]; any other value is a sound id;
#            None = no separate impact sound (the attack sound already contains it).
UNITS = {
    "militia":         {"race": "highmark", "material": "shield", "attack": "militia_attack", "impact": "melee",
                        "death": "militia_death", "spawn": "militia_spawn", "abilities": {}},
    "longbowman":      {"race": "highmark", "material": "flesh", "attack": "longbowman_attack", "impact": "arrow",
                        "death": "longbowman_death", "spawn": "longbowman_spawn", "abilities": {}},
    "knight":          {"race": "highmark", "material": "metal", "attack": "knight_attack", "impact": "melee",
                        "death": "knight_death", "spawn": "knight_spawn",
                        "abilities": {"charge_start": "knight_charge", "charge_hit": "knight_charge_impact"}},
    "monk":            {"race": "highmark", "material": "flesh", "attack": "monk_attack", "impact": "magic_impact",
                        "death": "monk_death", "spawn": "monk_spawn", "abilities": {"heal": "monk_heal"}},
    "trebuchet":       {"race": "highmark", "material": "wood", "attack": "trebuchet_attack", "impact": "boulder_impact",
                        "death": "trebuchet_death", "spawn": "trebuchet_spawn", "abilities": {}},
    "thornling":       {"race": "verdant", "material": "wood", "attack": "thornling_attack", "impact": "melee",
                        "death": "thornling_death", "spawn": "thornling_spawn",
                        "abilities": {"thorns": "thornling_thorns"}},
    "seedcaster":      {"race": "verdant", "material": "flesh", "attack": "seedcaster_attack", "impact": "seedcaster_impact",
                        "death": "seedcaster_death", "spawn": "seedcaster_spawn", "abilities": {}},
    "mossback_treant": {"race": "verdant", "material": "wood", "attack": "mossback_treant_attack", "impact": "melee",
                        "death": "mossback_treant_death", "spawn": "mossback_treant_spawn",
                        "abilities": {"regeneration": "mossback_treant_regen"}},
    "bloom_oracle":    {"race": "verdant", "material": "flesh", "attack": "bloom_oracle_attack", "impact": "bloom_oracle_impact",
                        "death": "bloom_oracle_death", "spawn": "bloom_oracle_spawn",
                        "abilities": {"heal": "bloom_oracle_heal"}},
    "elder_walker":    {"race": "verdant", "material": "wood", "attack": "elder_walker_attack", "impact": None,
                        "death": "elder_walker_death", "spawn": "elder_walker_spawn",
                        "abilities": {"uproot": "elder_walker_uproot"}, "footstep": "elder_walker_step"},
}

IMPACTS = {
    "melee": {"shield": "hit_melee_shield", "metal": "hit_melee_metal", "flesh": "hit_melee_flesh",
              "wood": "hit_melee_wood", "stone": "hit_melee_stone"},
    "arrow": {"shield": "arrow_impact_wood", "metal": "arrow_impact_metal", "flesh": "arrow_impact_flesh",
              "wood": "arrow_impact_wood", "stone": "arrow_impact_stone"},
}


def _highmark(material):
    return {"race": "highmark", "material": material, "place": "building_place_highmark",
            "construct_oneshots": ["construction_hammer", "construction_saw"],
            "construct_loop": "construction_loop_highmark", "complete": "building_complete_highmark",
            "destroyed": "building_destroyed_highmark"}


def _verdant():
    return {"race": "verdant", "material": "wood", "place": "building_place_verdant",
            "construct_oneshots": ["growth_creak"], "construct_loop": "growth_loop_verdant",
            "complete": "building_complete_verdant", "mature": "building_mature_verdant",
            "destroyed": "building_destroyed_verdant"}


BUILDINGS = {
    "barracks": _highmark("stone"), "archery_range": _highmark("wood"), "stable": _highmark("wood"),
    "monastery": _highmark("stone"), "siege_workshop": _highmark("wood"), "market": _highmark("wood"),
    "guild_hall": _highmark("stone"), "quarry": _highmark("stone"), "farm": _highmark("wood"),
    "mill": _highmark("wood"), "bakery": _highmark("stone"),
    "highmark_castle": {"race": "highmark", "material": "stone", "hit": "castle_hit_highmark",
                        "alarm": "castle_alarm_highmark", "destroyed": "castle_destroyed_highmark"},
    "bramble_nest": _verdant(), "pollen_spire": _verdant(), "root_hollow": _verdant(),
    "moonpetal_shrine": _verdant(), "ancient_seed": _verdant(), "sap_well": _verdant(),
    "verdant_castle": {"race": "verdant", "material": "wood", "hit": "castle_hit_verdant",
                       "alarm": "castle_alarm_verdant", "destroyed": "castle_destroyed_verdant"},
}

# Everything that is not tied to one unit or building type.
EVENTS = {
    "fallback_melee_attack": "swing_whoosh",
    "fallback_bow_attack": "bow_release",
    "fallback_magic_attack": "magic_cast",
    "fallback_magic_impact": "magic_impact",
    "fallback_siege_attack": "siege_launch",
    "fallback_siege_impact": "boulder_impact",
    "fallback_heal": "heal",
    "gold_tick": "gold_tick",
    "bounty": "coin_bounty",
    "purchase": "purchase",
    "not_enough_gold": "not_enough_gold",
    "resource_produced_stone": "stone_produced",
    "resource_produced_sap": "sap_produced",
    "bread_chain_connected": "bread_connected",
    "upgrade_complete": "upgrade_complete",
    "button_hover": "button_hover",
    "button_click": "button_click",
    "panel_open": "panel_open",
    "panel_close": "panel_close",
    "placement_snap": "placement_snap",
    "placement_valid": "placement_valid",
    "placement_invalid": "placement_invalid",
    "countdown_tick": "countdown_tick",
    "round_start": "round_start",
    "round_won": "round_won",
    "round_lost": "round_lost",
    "match_won": "match_won",
    "match_lost": "match_lost",
    "ambience_neutral": "amb_battlefield_wind",
    "ambience_highmark": "amb_highmark",
    "ambience_verdant": "amb_verdant",
    "music_highmark": "music_highmark",
    "music_verdant": "music_verdant",
}


def referenced_ids():
    ids = set(EVENTS.values())
    for u in UNITS.values():
        ids.update(v for k, v in u.items() if k in ("attack", "death", "spawn", "footstep") and v)
        if u["impact"] and u["impact"] not in IMPACTS:
            ids.add(u["impact"])
        ids.update(u["abilities"].values())
    for kind in IMPACTS.values():
        ids.update(kind.values())
    for b in BUILDINGS.values():
        for k, v in b.items():
            if k in ("race", "material"):
                continue
            ids.update(v if isinstance(v, list) else [v])
    return ids
