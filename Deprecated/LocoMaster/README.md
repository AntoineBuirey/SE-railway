# LocoMaster

LocoMaster is a Space Engineers programmable-block script for managing a locomotive grid from a tagged connector. The implementation is in `Program.cs`; keep the C# source in English and compatible with the project's C# 6 / programmable-block APIs.

## What it controls

The script searches blocks on the same physical grid as the programmable block (`Me.CubeGrid`):

- The first ship connector whose name contains `(top connector)` is used as the control connector.
- Every battery on that grid is set to **Recharge** while the connector is connected, and **Auto** while it is disconnected.
- Every gas tank on that grid has `Stockpile` enabled while connected and disabled while disconnected.
- Motor suspensions whose names contain `(loco engine)` are disabled while connected and enabled while disconnected. These are `IMyMotorSuspension` blocks, not `IMyThrust` thrusters.

Name-tag matching is case-insensitive and allows additional text before or after the tag. Other grids, including a grid attached through the connector, are not included in the controlled block lists.

## Commands

Run the programmable block with one of these arguments (case-insensitive; surrounding whitespace is ignored):

| Argument | Action |
| --- | --- |
| `connect` | Ask the selected connector to connect. |
| `disconnect` | Set batteries to Auto, turn off hydrogen stockpiling, enable tagged motor suspensions, then ask the connector to disconnect. |
| `switch connector` | Ask to disconnect if currently connected (preparing the systems first); otherwise ask to connect. |

These are requests to the connector, not guarantees that connection or disconnection will succeed. With no argument, the script continues to synchronize block states from the connector's current status. Unknown arguments are reported and do not request a connector action.

## Status display

The script runs every 100 game ticks. Each run reports connector state, tagged motor-suspension state and count, battery charge mode and aggregate charge, and hydrogen stockpile state and aggregate fill level. Output goes to both the programmable block's `Echo` output and its built-in screen (surface 0).

Battery percentage is calculated from total stored power divided by total battery capacity. Hydrogen percentage is calculated from stored capacity across all same-grid gas tanks divided by their total capacity. Thus both percentages are capacity-weighted grid totals, rather than an unweighted mean of individual block percentages.

If no matching connector is found, the script reports that condition and returns without updating the other blocks. If multiple connectors match the tag, only the first returned by the terminal system is used; keep the tag unique to avoid ambiguity.

## Implementation notes

- `Main(string argument, UpdateType updateSource)` handles both periodic updates and programmable-block arguments.
- `UpdateBlockStates(bool connected)` is the shared place to change the automatic battery, tank, and motor-suspension behavior.
- `Report(string message)` writes each status line to both output destinations.
- Keep any new block searches filtered by `block.CubeGrid == Me.CubeGrid` unless cross-grid control is explicitly intended.
- `Instructions.readme` is consumed by MDK as injected script instructions; this project overview is separate documentation and should remain in this README.

## Build

Build from the repository root with:

```powershell
dotnet build LocoMaster\LocoMaster.csproj --no-restore
```

The project targets .NET Framework 4.8 and uses the MDK2 programmable-block analyzers and packager configured in `LocoMaster.csproj`.
