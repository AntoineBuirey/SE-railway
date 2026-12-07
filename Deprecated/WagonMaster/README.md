# WagonMaster

WagonMaster is a Space Engineers programmable block script for controlling up
to two wagon doors from their corresponding train couplers. It also reports
the wagon's battery charge on the programmable block's built-in screen.

## What the script does

- Runs every 10 simulation ticks (`UpdateFrequency.Update10`).
- Finds configured couplers, doors, and batteries on the same cube grid as the
  programmable block. Blocks on attached subgrids are ignored.
- Controls each configured door when its coupler's
  `CouplingDevice_Coupled` state changes:
  - Coupled: enable and open the door.
  - Uncoupled: enable and close the door, then disable it after it is fully
    closed.
- Calculates the combined battery charge as total stored power divided by
  total maximum capacity. This is a capacity-weighted percentage, not an
  unweighted average of per-battery percentages.
- Does not change battery charge modes.
- Writes status messages both to programmable block `Echo` output and to
  surface 0 of the programmable block.

## Block naming

The two door/coupler pairs are configured in `Program.cs`, in the
`PairConfigurations` array:

| Pair | Coupler Custom Name | Door Custom Name |
| --- | --- | --- |
| Side 1 | `(train coupler) (side 1)` | `(train door) (side 1)` |
| Side 2 | `(train coupler) (side 2)` | `(train door) (side 2)` |

Names must match exactly, including capitalization and spacing. A pair is only
enabled when both its coupler and door are found. Either pair can be omitted;
missing blocks are reported as warnings. A partial pair is not controlled.

Battery names do not need a tag. Every `IMyBatteryBlock` on the programmable
block's cube grid is included in the charge calculation.

## Structure and behavior

- `PairConfiguration` holds the display name and exact block names for one pair.
- `DoorCouplerPair` holds the discovered blocks and state used to detect
  coupling transitions.
- `InitializeWagon()` discovers blocks and builds the configured pairs.
- `Main()` reports pair and initialization statuses, updates door behavior,
  displays battery charge, and writes the composed status to the programmable
  block screen.
- `DisplayWagonBatteryCharge()` reports the combined charge and battery count.
- `Report()` is the shared output path for both `Echo` and the screen text.

On the first update after discovery, each pair is initialized so the door is
also brought into the state appropriate for the coupler's current state.
When uncoupled, the door is disabled only after its status is `Closed`.

The block lists are refreshed during startup. `Main()` retries discovery while
no complete door/coupler pair has been found; if at least one pair is found,
the existing lists are retained for the lifetime of that programmable block
script run.

## Build and deployment

This is an MDK2 programmable block project targeting .NET Framework 4.8 and
C# 6. Build it from the repository root with:

```powershell
dotnet build WagonMaster\WagonMaster.csproj
```

The project uses the MDK2 analyzer and packager configured in the project file
and `mdk.ini`. A successful build packs the programmable block script for
deployment.

## Maintenance notes for coding agents

- Keep changes compatible with Space Engineers programmable block APIs and
  the project's C# 6 language version.
- Preserve same-grid filtering (`block.CubeGrid == Me.CubeGrid`) unless
  subgrid support is explicitly requested.
- When changing status output, use `Report()` so the message appears in both
  `Echo` and the programmable block screen.
- When adding a door/coupler pair, add its exact block names to
  `PairConfigurations`; avoid matching unrelated blocks by partial name.
- Battery handling is display-only. Do not change battery settings unless
  that behavior is explicitly requested.
