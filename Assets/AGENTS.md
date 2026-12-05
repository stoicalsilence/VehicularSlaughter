# Agent guide

## Project at a glance

- Unity project root: the parent of this `Assets` directory. Open that folder in Unity **2020.3.49f1** (`ProjectSettings/ProjectVersion.txt`).
- The game is a vehicle and on-foot horde survival project. Build scenes are `Assets/Scenes/MainMenu.unity` and `Assets/Scenes/testsce.unity`; the menu loads `testsce` for a run. Other scenes in `Assets/Scenes` are development scenes.
- Most first-party runtime code is in `Assets/Scripts`. There are also first-party installer scripts at the top of `Assets` and editor utilities in `Assets/Editor`. `Assets/Plugins`, `Assets/TextMesh Pro`, and parts of `Assets/GPTModels` contain imported or generated content; inspect ownership before changing them.

## Where to start

| Area | Entry points |
| --- | --- |
| Run and enemies | `Scripts/HordeManager.cs`, `Scripts/HordeEnemy.cs`, `Scripts/HordeSpawner.cs`, `Scripts/TerrainGenerator.cs` |
| Player and progression | `Scripts/PlayerStats.cs`, `Scripts/PlayerHealth.cs`, `Scripts/PlayerGun.cs`, `Scripts/PlayerInventory.cs`, `Scripts/PlayerLevelSystem.cs`, `Scripts/PlayerLevelRewardSystem.cs` |
| Vehicle | `Scripts/CarController.cs`, `Scripts/CarStats.cs`, `Scripts/PlayerVehicleInteractor.cs`, `Scripts/VehicleSeat.cs` |
| Tarot encounters | `Scripts/TarotEncounterDirector.cs`, `Scripts/TarotCardDefinition.cs`, `Scripts/TarotEffect.cs`, `Scripts/TarotRuntimeModifiers.cs`, and the individual `Tarot*Effect.cs` files |
| Menu and HUD | `Scripts/MainMenuStart.cs`, `Scripts/PauseMenu.cs`, `Scripts/RunOptions.cs`, `Scripts/HUD*.cs`, plus `*HUDInstaller.cs` and `TarotGameplayInstaller.cs` at the `Assets` root |

The tarot card definitions and effects are `ScriptableObject` assets under `Assets/TarotGenerated`. Editor installers and prefab builders can change scene objects and generate assets; read their code before running a menu command.

## Working in this repository

- Check `git status` first. Preserve existing user edits, especially scene, prefab, terrain, and generated asset changes.
- Unity references assets by GUID. Keep an asset and its `.meta` file together when adding, moving, or deleting it. Avoid recreating `.meta` files for existing assets.
- Many gameplay dependencies are assigned through serialized fields in scenes and prefabs. When changing a component's fields or behavior, inspect its scene/prefab references and validate in the Unity Editor; a C# compile alone does not check those links.
- Put editor-only code under `Assets/Editor` or guard it with `#if UNITY_EDITOR`. Keep runtime code compatible with the project's Unity version and installed packages (`Packages/manifest.json`).
- For a gameplay change, let Unity import and compile, check the Console, then play the affected scene and path. The project includes Unity Test Framework, but no dedicated first-party test assembly was found; use focused tests when a change warrants them.
- Use direct project access and playtest in the Unity engine for verification. Do not ask to use or invoke the Computer Use skill for this project.
- Do not commit generated `Library`, `Temp`, `Obj`, `Logs`, `UserSettings`, or IDE project files. The repository's `.gitignore` covers these.

## Text and UI formatting

- Never use the middle dot (`·`) as a separator in text or UI. Use a comma, slash, colon, or plain space as appropriate.
- Never use the Unicode arrow (`→`). Use the ASCII arrow (`->`) instead.
