# Player weapon profiles

Select the player in `Scenes/testsce.unity`. On `PlayerGun`, choose **Starting Weapon Profile**:

- **Deagle** preserves the previous weapon stats, sounds, animations and effects: 7 rounds, 10 damage, 4 shots per second, 2.2-second reload.
- **MP5** uses the MP5 rig, clips and sounds: 30 rounds, 5 damage, 12 shots per second, 3.5-second reload. These are starting balance values and can be edited on the asset.

The profile is copied once in `PlayerGun.Awake`. Items and level rewards continue changing `PlayerStats` during the run, without modifying the profile asset. Changing the Inspector profile during Play Mode does not switch weapons. Leaving the profile empty uses the original scene settings.

## Adding a weapon

1. Use **Create / Weapons / Player Gun Profile**, or duplicate an existing profile.
2. Set its starting stats, controller, idle/shoot/reload clips, sounds, casing prefab and visual settings. Controller state names must match the clip names. Set the reload state's Speed Multiplier to the profile's float parameter (normally `ReloadSpeed`), and set Reload Animation Reference Duration to the clip's original duration.
3. Add the arms rig beneath the player's first-person camera. Add an entry to `PlayerGun / Weapon Viewmodels`, assigning the profile, arms Animator, muzzle Transform, muzzle flash GameObject and casing eject Transform. Attachment points should be under the active animated weapon, so they follow its motion.
4. Put `WeaponAnimationEvents` on the Animator object. `PlayerGun` also adds and binds it at startup if missing. Reload clips call `PlayReloadSound`, `PlayMagazineOutSound`, `PlayMagazineInSound`, `PlayBoltActionSound` or `PlayShellInsertSound` at the appropriate frames. The MP5's existing `PlayShellInsertSound` event plays its charging-handle-back sound.
5. Select the profile in Starting Weapon Profile before playing. The selected rig is enabled and other registered rigs are disabled at startup. The radio automatically uses the selected rig.

Runs launched from the main menu use the confirmed loadout, including on retry. Direct play in a development scene uses the Inspector's Starting Weapon Profile. The item assets in `Assets/Loadout` hold the display name, preview art and bullet text (one line per bullet). On the Run Loadout catalog, add items to the roster and assign rewards and VS Token prices under Supplies. Keep each item's save ID unique and stable across releases.

## Kar98k

The Kar98k is the starting profile in `testsce`. It holds five rounds. Each shot plays the rifle report followed by the bolt cycle. A reload requested during a shot begins after the cycle finishes.

Reload opens the bolt once, uses one stripper clip per five missing rounds, inserts any remaining rounds individually, then closes the bolt. The insert animations call `InsertAmmo` as the rounds seat. Firing during a reload requests an early close after the current insertion. Press fire again once the rifle is ready.

The profile’s reload duration sets the time for an empty five-round reload. Capacity upgrades add insertion time, and reload-speed upgrades scale every reload stage. The Animator states use the clip names and run at speed one. PlayerGun selects the next state and applies the playback speed and blend.
