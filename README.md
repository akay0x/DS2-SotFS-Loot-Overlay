# DS2: SotFS Loot Overlay

Read-only loot tracker, boss counter, AR calculator, and level planner overlay for **Dark Souls II: Scholar of the First Sin** built with C# (.NET 10 WinForms) and SQLite.

## Features
- **Live Loot & Progress Tracker:** Automatically tracks collected items, Estus Shards, Sublime Bone Dust, covenant ranks, and boss kills across all base game and DLC areas.
- **Read-Only Live Sync + Save Fallback:** Reads live game state using `ReadProcessMemory` only (no memory writes, no DLL injection, no save modification). Includes a Save-File-Only (`.sl2`) fallback mode.
- **AR Calculator & Level Planner:** Exact in-game AR formulas for all weapons, infusions, rings, and spells, plus a Level Up / Rebirth / Hybrid stat optimizer.
- **Compact Mini-HUD:** Lightweight pinned-item and boss tracker overlay with controller (`L3+R3`) toggle support.

## Safety
Strictly read-only (`PROCESS_VM_READ` / `ReadProcessMemory`), working the same way as LiveSplit autosplitters. It never modifies game memory, game files, or save files.

## Build From Source
1. Install **.NET 10 SDK** (Windows x64).
2. Clone or download this repository.
3. Open a terminal in the project folder containing `DS2LootOverlay.csproj` and run:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

4. The output folder will contain `DS2LootOverlay.exe`, `e_sqlite3.dll`, `loot_data.json`, and `weapons_ar.json`.
