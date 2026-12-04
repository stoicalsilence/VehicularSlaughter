# The Moon — Mortar Emplacements v1.0
Unity 2020.3.49f1 / Built-in Render Pipeline / C# 8 compatible source.

## Import and test
1. Copy the `Scripts`, `Shaders`, `Audio`, `Art`, and `Editor` folders into a new folder under Assets (e.g. `Assets/TarotMoon`). Keep the Editor script in an Editor folder. All files are new; do not replace any existing scripts or run the old Tarot gameplay installer.
2. Wait for Unity to import and compile. Run **Tools > Combat FX > Create Moon Mortar Kit**. Select an existing folder inside Assets. The tool creates a unique `MoonMortarGenerated` subfolder with editable emplacement, shell, launch FX, impact FX prefabs, materials, texture assets and `Effect_Moon.asset`. The supplied PNG is imported as a Sprite and the supplied three WAV clips are located by name and wired automatically. The tool does not edit your scenes or existing Tarot cards. If a clip or icon was renamed, assign it manually.
3. Open your existing Moon TarotCardDefinition: assign the generated Effect_Moon to Effect, set Enabled For Draw true, positive Draw Weight, existing Moon artwork/preview prefab and HUD sprite. Suggested consequence type `RECURRING / REST OF RUN`, category `Objective` (or Combat if preferred), description `Mortar emplacements begin appearing across the battlefield, raining destruction from afar.` Keep card ID unique and unchanged if already assigned. Ensure Moon is in TarotEncounterDirector's deck, Preview Mode OFF, at least 3 eligible cards. No changes to the director or HordeManager needed.
4. Check the generated emplacement's layer (default 7, your existing enemy layer). Its base, receiver and exposed core have solid colliders; the projectile and FX do not. Your player/turret hit masks and collision matrix must include its solid colliders, just as for The Sun. Check Ground Marker Material, shell/FX and sound references. Assign your existing reward crate prefab to DestructibleEnemyStructure if desired (default chance 0.5 but no crate assigned). Base HP 400, scales with threat by default, XP 150. It has a 2x surface weakpoint on the exposed blue core. Health bar and compass register through the existing structure initialization.
5. For rapid iteration, set the effect's first delay min/max to 0 and the attack's initial grace to 1. Enable debug logging if desired. Use the existing live Tarot draw or the optional debug runner below.

### Optional direct test (Editor only)
Attach `MoonMortarDebugRunner` to a separate enabled scene object, assign Effect_Moon, the Moon card and optionally HordeManager. During an unpaused, running Play Mode session use the component context menu **Start Moon test (Play Mode)**. Use **Stop Moon test** to retire everything without rewards. This bypasses actual card selection, does not update Tarot history and stops when the real Moon card becomes active. Do not leave multiple debug runners in a scene. The debug runner has no behavior in player builds. It honors the configured spawn delays. For real tests of selection/collection, use the actual card.

## Balancing: two configuration locations

### Effect_Moon asset — map pressure
- Maximum active emplacements: 2 (1–8 supported); count is captured at activation, including structures still being placed.
- Spawn distance 120–220 m from current occupied car or on-foot player. TerrainGenerator owns slope, POI clearance, boundary and scenery blocker rules. Failed placement retries after 3s. No relocation when outrun.
- First slot spawns 10–25s after activation; additional slots scheduled 75–120s apart from the preceding slot's initial scheduled time. Destroyed slots independently refill after 90–150s, not immediately. A failure to find terrain for one slot does not stop the others.
- Optional placement animation delay: 0s for generated standalone prefab. Assign your animated wrapper prefab containing exactly one active MortarEmplacementAttack and set delay to match animation. Structure is not targetable until initialization, attack is not ticked until then. Solid colliders remain enabled during placement (same approach as Sun). The wrapper is removed when its mortar dies. Optional placement FX and sound on the attack play at initialization; use animation events on your wrapper if you need other timings.
- Safety budgets: max 48 airborne shells and 24 scorch marks per effect. Over-budget launches wait, oldest scorch marks removed first. FX and trails are short-lived.

### MortarEmplacementAttack on prefab — behavior
| Section | Defaults / notes |
|---|---|
| Fire mode | Barrage, 3 shells (2–12), 0.6s spacing; Single Shell is one shell per cycle |
| Barrage targeting | Lock Entire Barrage: one sampled centre, different offsets; Resample Before Each Shot: centre follows player between launches ONLY |
| Barrage cooldown | 10–16s AFTER last launch; not after impact |
| Single cooldown | separate 5–8s by default; disable Use Separate Single Cooldown for identical cadence A/B test |
| Grace, range | 4s after placement, min 0m, max 0 = unlimited horizontal range |
| Accuracy | First scatter 1m; secondary scatter 6–10m distributed around the centre; 0 lead = no movement prediction |
| Lead | on foot .15s, car .1s, max 8m. Samples actual CC/Rigidbody velocity, never homes after launch |
| Flight | 3s min/max; height 45m above the linear muzzle-to-impact line, optional height-per-metre, cap 100m |
| Warning | 2.5s, clamped to flight duration; actual blast radius, terrain mesh, adjustable tint/fill/offset |
| Blast | radius 5m, vertical reach 5m, edge damage 50% if distance falloff on; collider-surface approximation |
| Damage | player 25, occupied car 20, horde 100, knockback 8. Separate optional parked vehicle damage and other structure damage (60), off by default. Never damages firing structure. Optional threat scaling: hostile damage uses EnemyDamageMultiplier, horde damage uses EnemyHealthMultiplier, capped at 3x by default, both off. Values captured when shell launches. |
| Recoil | 0.45m, 0.25s return; yaw/pitch speeds, elevation bounds and snap-on-launch adjustable |
| FX | shell, muzzle, explosion prefabs and independent scales/lifetimes; defaults 1, 2s muzzle, 5s impact; tail 1.5s |
| Scorch | radius 3.5m, lifetime 40s, fade 8s, opacity .72; can disable |
| Sound | launch .85 / 260m, whistle .7 / 100m, impact .95 / 160m; whistle begins 1.4s before landing; optional placement sound |

## Design decisions / limitations
- Uses an authored deterministic arc, not rigidbody ballistic simulation. Shells intentionally pass through scenery and do not hit moving actors mid-flight. They always detonate at the committed terrain point, not at an early collision outside the warning. Blast ignores cover, and is horizontal-radius plus vertical-reach based. No roof or line-of-sight protection. This matches the warning-circle design and avoids invisible early impacts.
- A shell can damage each horde enemy once per impact, not once per collider. Uses SpawnGeneration to avoid damaging pooled/reused targets after nested effects. Independent damage values require a dedicated overlap pass rather than calling ExplosionUtility.DamageEnemies (which damages all structures and horde with the same value). Uses the existing public damage APIs, not a second damage system. Driver damage routes through PlayerHealth.TakeDamage(vehicleDamage), so existing fallback cooldown and Tarot protection still apply; rapid barrages may have later hits rejected by this cooldown. Parked car uses CarController.TakeVehicleDamage. Horde damage uses normal TakeDamage and can award ordinary kill XP/items; no special kill credit added. Death/run shutdown cancels outstanding shell damage and clears owned resources. If the firing emplacement is destroyed during a live run, its launched shells still land.
- Ground telegraphs and scorch are separate terrain-conforming meshes, shared shader/material with property blocks, not modifications to SolarScorchMarks. Very steep slopes may need a higher warning surface offset; no projection onto props or roof surfaces. At map borders the warning mesh is clipped by clamping vertices to the terrain extent. Damage still uses the circular radius. No per-frame ground raycasts.
- Model is an editable low-complexity Unity primitive prototype, not an FBX/hand-finished asset. Replace with custom meshes as desired. YawPivot local +Z forward; PitchPivot rest horizontal, positive local Z points along barrel; optional RecoilPivot is a child of PitchPivot with +Z barrel direction; ShellOrigin at muzzle under pitch. Aim point must lie in a solid collider. Decorative muzzle bore is a dark disc. Barrel orientation approximates the authored arc (visual elevation clamp, no physical accuracy requirement). Preserve the collider/weakpoint setup when swapping models.
- Prefab generator uses Shader.Find only in Editor; runtime uses assigned material references. Built-in fog supported; bloom optional. Incoming whistle pauses with scaled gameplay. Short launch/impact one-shots use your existing AudioManager.Play3D behavior. Sounds are newly synthesized, mono PCM WAV; no external samples. Audition and tune volumes in Unity.
- Verified against the eight supplied source files and pasted interfaces, plus static file/package checks. No Unity Editor, C# compiler with Unity references, or scene available here; actual compilation, particle rendering and tuning remain local validation steps.

## Suggested playtest
- Single shell vs barrage, while stationary, running and driving. Verify all landing rings remain fixed and match damage.
- Move outside the red ring, stand in its edge, then intentionally stay in it. Test horde baiting, parked-car toggle and Death Tarot grace.
- Destroy a mortar while shells are airborne; check remaining shells land and no further shots launch. Verify XP, compass, weakpoint, turret marking, replacement delay.
- Pause during flight, resume, die mid-barrage or return to menu; verify flight and timers freeze and cleanup occurs.
- Test terrain slopes, map edges, crowded overlap and active cap. If shells are hard to see, increase Shell Scale, trail width or smoke particle size rather than changing the physical blast radius.
