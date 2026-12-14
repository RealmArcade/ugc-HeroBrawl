# Warlock — ability and VFX readability guide

This guide is the reference for the 21 abilities and the 5 passives. It says what a player must read, with which colour, in which shape, and for how long. The templates it names live in `metadata.json` under `Templates.Vfx`.

## 1. Read order

The camera sits about 25 m above and 35 m behind the hero, looking down at roughly 45°. A player reads a fight from above, with the eyes on the hero, not on the effect.

Every effect must read in this order:

1. **Silhouette** — the shape tells what happened, with no colour.
2. **Motion** — a ring grows, a column rises, a disc turns.
3. **Colour** — the family tells which kind of ability it was.
4. **Detail** — the texture and the noise are the last layer and may be lost.

An effect that needs its colour to be recognised fails on the lava floor and fails for a colour-blind player. Test it in grayscale.

## 2. Palette

Four families. Each family is a dark base, one contrast colour and a small near-white core.

| Family | Base | Contrast | Core | Abilities |
| --- | --- | --- | --- | --- | --- |
| Slag — earth, walls, chains | `#0d0f0c` | `#8fe36a` acid green | `#f0ffe8` | Hook of Slag, Quake Palm, Slag Bloom, Slag Rampart, Cinder Mend, Grave Anchor, Slag Tide, Colossus of Slag |
| Ash — cold, void, movement | `#0c1016` | `#8fd0ff` cold blue | `#f4fbff` | Ash Lance, Vent Ride, Ash Veil |
| Ember — heat, gold | `#140d0a` | `#ffd24a` gold | `#fffaf0` | Emberstep, Anvil Fist, Molten Plate, Ember Recall, Anvil From Heaven, Caldera Break, Ember Shove |
| Brand — curse, violet | `#120a14` | `#c07bff` violet | `#f6ecff` | Cinder Chain, Searing Brand, The Pit Answers |

Rules:

- **No red or orange body.** The arena floor is lava and the ambient light is warm; a red effect dissolves into it. Gold is the only warm colour and it is an accent, never a fill.
- **The core stays near-white and small.** The core is the part that survives at 25 m; a large core turns the effect into a plain blob.
- **The contrast colour carries the family.** A player learns four colours, not twenty-one.
- **Green and violet are chosen on purpose.** Both stay distinct from a warm floor for the two common colour-blindness types, and both differ in brightness from the floor, so the shape still reads with no colour at all.
- **A core that is brighter than the contrast colour by less than one stop disappears.** The table below states the values the templates carry today; they were set by looking at the marks over lava, in colour and in grayscale, and they are what a new effect copies.
- **The mask values are the readability budget.** `LuminanceThreshold` and `LuminanceSmoothness` decide how much of the texture becomes the mark, and `CoreThreshold` decides how much of that mark is near-white core. A wide mask gives a pale rectangle; a narrow one gives a few grains.

## 3. Shape language

| Primitive | Reads as | Used for |
| --- | --- | --- |
| `LightShaft` | a line, or a column that rises | lances, beacons, meteors |
| `RibbonRing` | a ring that grows outward | shockwaves, chains, anchors |
| `GroundPlane` | a mark that lies flat | trails, brands, tides |
| `VortexDisc` | a disc that turns | blooms, pits |
| `FunnelCone` | a column that widens upward | vents, eruptions |
| `CrossQuad` | a burst that reads from any angle | punches, hooks |
| `AuraCapsule` | a glow that wraps a body | passives, growth |
| `AuraSphere` | a round glow around a body | heals, last stand |
| `Wall` | a solid slab | the rampart |

### Values the templates use

| Templates | `LuminanceThreshold` | `LuminanceSmoothness` | `CoreThreshold` | `EmissionBoost` |
| --- | --- | --- | --- | --- |
| Grave Anchor, Quake Palm, Slag Bloom, Cinder Chain, Slag Tide, The Pit Answers | 0.25 | 0.15 | 0.6 | 2.4 |
| Emberstep Trail | 0.22 | 0.25 | 0.6 | 2.4 |
| Searing Brand | 0.08 | 0.12 | 0.6 | 2.4 |
| Molten Plate | 0.15 | 0.2 | 0.1 | 2.8 |

A shape that lies flat on the ground needs a larger quad and a tiled texture (`ScaleOffset` 3.4, `BaseUvScale` 3) before its mask reaches the eye: a small quad of a dim texture leaves a few grains on the floor, and that reads as nothing.

A flat mark follows the height of the terrain: its mesh samples the ground every half metre and sits 3 cm above it, so a mark on a slope bends with the hill instead of sinking into it. The mark is not tilted with its two ends, because the terrain between them is not a straight line.

The mask is set per texture, not per family. A bright texture such as Emberstep Trail's already passes most of its pixels at 0.22, so it keeps that value. A dim texture such as Searing Brand's passes only a fifth of its pixels there, and the mark reads as a few grains; it uses 0.12 with a smoothness of 0.15, which brings the mark to the same share of the quad as Emberstep Trail without a higher `EmissionBoost`. Read the texture's mean brightness before you copy a threshold from another mark.

A cast that happens at a place uses a shape on the ground. A cast that happens to a body uses a shape on the body. A cast that travels uses a line.

## 4. Timing

| Beat | Length | Rule |
| --- | --- | --- |
| Telegraph | 0.35–1.2 s | the shape shows before the damage; a longer cast gets a bigger shape |
| Impact | 0.15–0.30 s | one bright moment, then decay; never two flashes for one hit |
| Residue | 1.5–4 s | a mark that stays and says where the hit landed |
| Aura | continuous | only two passives keep one; the other three flash for 0.5 s |

The telegraph is the part that makes a fight readable: it tells the opponent where to step. The impact is the reward. The residue is the memory.

## 5. Budget

| Pool | Cap | Owner |
| --- | --- | --- |
| World effects | 24 | authority (`MaximumActiveWorldVfx`) |
| Ground decals | 24 | each screen (`MaximumGroundDecals`) |
| Cast telegraphs | 16 | each screen (`MaximumActiveCastTelegraphs`) |

Rules:

- Only effects with a gameplay use take a world effect: the wall, the anchor, the beacon, the pillars. They block, hold or mark a place for as long as they stand.
- Trails, scorch marks and marks on the floor use `SpawnGroundDecal`. They are drawn by each screen and never take a world slot.
- A sound that marks a hit uses `PlaySoundAt`, so it comes from the point of the hit. Each ability plays one sound, at the place its effect lands; an ability template states no cast sound of its own, so a cast is never heard twice.
- Where an effect lands after a delay, its sound comes with the hit and not on the cast: Slag Bloom at 0.8 s, Anvil From Heaven at 1.2 s, Ember Shove at 0.9 s.
- A map that draws every tick cannot silence the match: the audio service drops the quietest voice.

## 6. Ability table

### Row 1 — cheapest row (153 gold), keys S D F G H

| Key | Ability | Template | Primitive | Family | Duration | Sound |
| --- | --- | --- | --- | --- | --- | --- |
| S | Ash Lance | `warlock/ash_lance` | LightShaft | Ash | 0.35 s | `fireball` |
| D | Hook of Slag | `warlock/slag_hook` | CrossQuad | Slag | 0.40 s | `chain_link_rattle` |
| F | Emberstep | `warlock/emberstep_trail` | GroundPlane | Ember | 1.5 s | `blade_slash_whoosh` |
| G | Quake Palm | `warlock/quake_palm` | RibbonRing | Slag | 0.50 s | `earthquake_shock_thud` |
| H | Slag Bloom | `warlock/slag_bloom` | VortexDisc | Slag | 0.90 s | `fireball_blast_roar` |

### Row 2 — 160 gold, keys Z X C V B

| Key | Ability | Template | Primitive | Family | Duration | Sound |
| --- | --- | --- | --- | --- | --- | --- |
| Z | Anvil Fist | `warlock/anvil_fist` | CrossQuad | Ember | 0.35 s | `mace_impact_heavy` |
| X | Slag Rampart | `warlock/rampart_wall` | Wall | Slag | 4 s | `wall_mortar_crumble` |
| C | Cinder Chain | `warlock/cinder_chain` | RibbonRing | Brand | 0.60 s | `chain_lightning` |
| V | Vent Ride | `warlock/vent_ride` | FunnelCone | Ash | 0.80 s | `earthquake_thump_rumble` |
| B | Cinder Mend | `warlock/cinder_mend` | AuraSphere | Slag | 0.80 s | `healing_glow_pulse` |

### Row 3 — 173 gold, keys T Y U I O

| Key | Ability | Template | Primitive | Family | Duration | Sound |
| --- | --- | --- | --- | --- | --- | --- |
| T | Ash Veil | `warlock/ash_veil` | AuraCapsule | Ash | 4 s | `forest_wind_rustle` |
| Y | Molten Plate | `warlock/molten_plate` | RibbonRing | Ember | 5 s | `armor_jingle_metal` |
| U | Grave Anchor | `warlock/grave_anchor` | RibbonRing | Slag | 6 s | `chainmail_chafe_rattle` |
| I | Searing Brand | `warlock/searing_brand` | GroundPlane | Brand | 3 s | `burning_torch_crackle` |
| O | Ember Recall | `warlock/ember_beacon` | LightShaft | Ember | 6 s | `holy_light_beam` |

### Row 4 — 200 gold, keys J K L N M

| Key | Ability | Template | Primitive | Family | Duration | Sound |
| --- | --- | --- | --- | --- | --- | --- |
| J | Anvil From Heaven | `warlock/anvil_fall` | LightShaft | Ember | 1.2 s cast + 0.6 s impact | `earthquake_shock_impact` |
| K | Slag Tide | `warlock/slag_tide` | GroundPlane | Slag | 1.2 s | `rocky_ground_crack` |
| L | The Pit Answers | `warlock/pit_answers` | VortexDisc | Brand | 0.80 s | `petrify_stone_crack` |
| N | Colossus of Slag | `warlock/colossus_of_slag` | AuraCapsule | Slag | 8 s | `battle_shout_roar` |
| M | Caldera Break | `warlock/caldera_break` | FunnelCone | Ember | 1.5 s | `hammer_crush_stone` |

### Any row — key P

| Key | Ability | Template | Primitive | Family | Duration | Sound |
| --- | --- | --- | --- | --- | --- | --- |
| P | Ember Shove | `warlock/quake_palm` | RibbonRing | Ember | 0.90 s | `hammer_swing_whoosh` |

## 7. Passives

| Passive | Template | Layer | Sound | Rule |
| --- | --- | --- | --- |
| Ashen Vitality | `warlock/cinder_mend` | flash | `healing_glow_pulse` | 0.5 s glow when the passive heals |
| Cinder Aura | `warlock/cinder_aura` | aura | none | continuous while the burn is on |
| Molten Skin | `warlock/molten_plate` | flash | `armor_jingle_metal` | 0.5 s ring when it blocks a hit |
| Sparkstride | `warlock/emberstep_trail` | flash | `blade_slash_whoosh` | 0.5 s mark when it grants speed |
| Last Ember | `warlock/last_ember` | aura | none | continuous below the health threshold |

Two passives keep an aura because they are always on. The other three fire on an event and flash for half a second, which is the only length a player can connect to an event he just saw.

## 8. Adding an effect

1. Pick the family from the role of the ability, not from its name.
2. Pick the primitive from the shape the player must read.
3. Set a small near-white core and a contrast colour that differs from the family's neighbours.
4. Look at it from the match camera, over lava, in grayscale, before wiring it.
5. If it marks a place, use a decal. If it blocks, holds or must be drawn for as long as it stands, use a world effect.
6. Add the row to this table in the same change.
