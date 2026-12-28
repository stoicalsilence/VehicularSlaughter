# Agent guide

## Project at a glance

- Unity project root: the parent of this `Assets` directory. Open that folder in Unity **2020.3.49f1** (`ProjectSettings/ProjectVersion.txt`).
- testsce.unity is the main game. MainMenu.unity is the main menu.
- When reasonable, try to be context efficient to save usage

## Where to start

| Area | Entry points |
| --- | --- |
| Run and enemies | `Scripts/HordeManager.cs`, `Scripts/HordeEnemy.cs`, `Scripts/HordeSpawner.cs`, `Scripts/TerrainGenerator.cs` |
| Player and progression | `Scripts/PlayerStats.cs`, `Scripts/PlayerHealth.cs`, `Scripts/PlayerGun.cs`, `Scripts/PlayerInventory.cs`, `Scripts/PlayerLevelSystem.cs`, `Scripts/PlayerLevelRewardSystem.cs` |
| Vehicle | `Scripts/CarController.cs`, `Scripts/CarStats.cs`, `Scripts/PlayerVehicleInteractor.cs`, `Scripts/VehicleSeat.cs` |
| Title, loadout and unlocks | `Scenes/MainMenu.unity`, `UI/Title.prefab`, `UI/Loadout.prefab`, `UI/Unlocks.prefab`, `Scripts/MainMenuStart.cs` |
| Shared menus and run screens | `UI/Menu Screens.asset`, `UI/Components/`, `Scripts/UI/`, `Scripts/PauseMenuView.cs` |
| Gameplay HUD | `Scenes/testsce.unity`, `UI/HUD/`, `UI/Resources/Hud Widgets.asset` |

## Working in this repository

- When modeling, reuse the project's ambientCG materials unless the model needs a new material.
- Avoid decorative diagonal stripes, slashes, and rows of slanted bars on models.
- Implement new features in a way it's simple for a human to take over and iterate over it once you are done with a task. Reuse existing data and expose settings in the Inspector.
- Check `git status` first. Preserve existing user edits, especially scene, prefab, terrain, and generated asset changes.
- Put editor-only code under `Assets/Editor` or guard it with `#if UNITY_EDITOR`. Keep runtime code compatible with the project's Unity version and installed packages (`Packages/manifest.json`).
- For a gameplay change, let Unity import and compile, check the Console, then play the affected scene and path. The project includes Unity Test Framework, but no dedicated first-party test assembly was found; use focused tests when a change warrants them.
- Use direct project access and playtest in the Unity engine for verification. Do not ask to use or invoke the Computer Use skill for this project.
- Think about controller support

## Text and UI formatting

- Avoid redundant HUD labels when a visual cue already communicates the state (-> Avoid AI Smell in UI)

- Author player-facing layouts with Unity uGUI Canvases, RectTransforms and TextMeshPro in scenes or prefabs. Keep the saved hierarchy as the source of truth. Do not construct screens or individual controls in runtime code or overwrite Inspector edits with a generator.
- In `MainMenu`, show one of the Title, Loadout or Unlocks prefab instances at a time for editing. Restore Title active and the other two inactive. For shared screens, open the prefab from `Menu Screens.asset` in Prefab Mode. Settings tabs and repeating rows live in `UI/Components/`.
- Keep references on the view components in `Scripts/UI/` wired in the Inspector. Runtime code can bind data, handle input, animate, switch pages and instantiate authored prefabs for shared pages or dynamic entries. Keep the HUD widget catalog under Resources.
- Use 16:9 as the baseline with Canvas Scaler set to Scale With Screen Size / Expand. The HUD uses 1920 x 1080 and menu pages use the equivalent 1208.889 x 680 design units. Stretch full-screen layers, anchor HUD elements to their edges and keep dialogs centered.
- Verify at 16:9 and 16:10 plus a narrower or wider aspect. Check mouse hit targets, keyboard and controller focus, Back/Cancel and reopening screens. Compare the same states before and after layout refactors.

- Never use the middle dot (`·`) nor a slash (`/`) as a separator in text or UI.
- Never use the Unicode arrow (`→`). Use the ASCII arrow (`->`) instead.
