<img width="1574" height="795" alt="Screenshot 2026-12-22 013517" src="https://github.com/user-attachments/assets/ac59ee61-4abc-433d-9319-8fbd2273c5fb" />
# StabilisedHalfLinks (AuroraPatch mod)

**Targets Aurora C# 3.3.1.** (Finds both galactic map link painters structurally via IL scanning rather than by obfuscated name alone, and fails closed if the expected `DrawLine` call is not found.)

On both the **2D and 3D galactic maps**, any jump point link that has a jump gate (stabilisation) at **only one end** is drawn **half orange and half normal**—with the orange half starting at the stabilised side so you can tell at a glance which end has the gate:

| Link State | Drawn As |
|---|---|
| Gate at neither end | Normal link colour (unchanged) |
| Gate at **one** end | **Half stabilised colour (orange), half normal** *(this mod)* |
| Gate at both ends | Whole line in the stabilised colour (vanilla Aurora) |
| Military-restricted link | Keeps its restricted colour (no orange half) |

On the 3D galactic map, the half-stabilised colouring only appears when **Show Stabilised Links** is ticked, matching vanilla behaviour for fully stabilised links.

<img width="1574" height="795" alt="Screenshot 2026-12-22 013517" src="https://github.com/user-attachments/assets/b89d6b41-6ad6-444e-93f3-14aa3f17b6bb" />


> [!CAUTION]
> **Do not report bugs on a modded save file.** Never submit bug reports to the Aurora developer using a save file created or played with this (or any other) mod installed.

## What problem it solves

In vanilla Aurora, a jump link only turns orange once **both** ends have a completed jump gate (`JumpGateStrength > 0`). If you have stabilised one side of a jump point but not the other, the map gives no visual indication—forcing you to click into each system to check. This mod splits one-sided links down the middle so you can instantly spot which side already has a gate and which side still needs one.

## Install

1. Ensure **AuroraPatch** is already installed in your Aurora folder (providing `AuroraPatch.exe` and `0Harmony.dll`).
2. Download the release `.zip` and extract it into `<Aurora>\Patches\` so that `StabilisedHalfLinks.dll` sits inside `<Aurora>\Patches\StabilisedHalfLinks\`.
3. Launch Aurora via `AuroraPatch.exe`, tick **StabilisedHalfLinks**, and check `AuroraPatch.log` for:
   ```text
   [StabilisedHalfLinks] Active. 2D galactic map: Enabled. 3D galactic map: Enabled.
   ```[cite: 16, 17]

## Building from source

If you prefer to compile the mod yourself (or customize the override colour / line width in `StabilisedHalfLinks.cs`):

1. Ensure the **.NET Framework 4.8 targeting pack** and **.NET SDK** are installed[cite: 18].
2. *(Optional)* Adjust the tuning knobs inside `Half` in `StabilisedHalfLinks.cs`:
   - `ColourOverride` (default `null`, which uses Aurora's own *Stabilised Connections* colour; set to e.g. `Color.Orange` to force a fixed colour)
   - `MinimumWidth` (default `3f`, matching Aurora's width for fully stabilised links)[cite: 16, 17]
3. Open a terminal in the project folder and run:
   ```powershell
   dotnet build -c Release -p:AuroraRoot="C:\Path\To\Aurora"
