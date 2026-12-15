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

The tarot card definitions and effects are `ScriptableObject` assets under `Assets/TarotGenerated`. Editor installers and prefab builders can change scene objects and generate assets; read their code before running a menu command.

## Working in this repository

- Check `git status` first. Preserve existing user edits, especially scene, prefab, terrain, and generated asset changes.
- Put editor-only code under `Assets/Editor` or guard it with `#if UNITY_EDITOR`. Keep runtime code compatible with the project's Unity version and installed packages (`Packages/manifest.json`).
- For a gameplay change, let Unity import and compile, check the Console, then play the affected scene and path. The project includes Unity Test Framework, but no dedicated first-party test assembly was found; use focused tests when a change warrants them.
- Use direct project access and playtest in the Unity engine for verification. Do not ask to use or invoke the Computer Use skill for this project.

## Text and UI formatting

- Never use the middle dot (`·`) as a separator in text or UI. Use a comma, slash, colon, or plain space as appropriate.
- Never use the Unicode arrow (`→`). Use the ASCII arrow (`->`) instead.