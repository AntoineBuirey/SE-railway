# Train programmable-block scripts

LocoMasterV2 and LocoDisplay are Space Engineers programmable-block scripts for managing locomotive control and cab displays; PassengerWagonMaster and CargoWagonMaster manage passenger- and cargo-wagon grids. WagonMasterV2 remains available as a generic wagon script and is reported as a passenger wagon. The train scripts use the common C# 6 programmable-block code in the `Shared` project.

## Definitions of terms

term | definition
--- | ---
wagon | A wagon is a physical grid that does not have any control seat, and is not able to move by itself.
locomotive | A locomotive is a physical grid that has at least one control seat, and is able to move by itself. It can have one or two control seats, one in each direction, and can be controlled from either of them.
element | An element is a physical grid, which can be a locomotive or a wagon.
train | A train is a set of elements connected together, it can have one or more locomotives, and one or more wagons. A train can be controlled from any of its locomotives.


## Referenced blocks

### Common to both scripts

type | block name tag | usage | quantity
--- | --- | --- | ---
IMyDoor | `(train door) (left)` | The left lateral doors. | > 0
IMyDoor | `(train door) (right)` | The right lateral doors. | > 0
IMyDoor | `(train door) (front)` | The front door. | 0 or 1
IMyDoor | `(train door) (rear)` | The rear door. | 0 or 1
IMyTerminalBlock | `(train coupler) (front)` | The front coupler. | 0 or 1
IMyTerminalBlock | `(train coupler) (rear)` | The rear coupler. | 0 or 1
IMyLightingBlock | `(train light) (front)` | The front light. | >= 0
IMyLightingBlock | `(train light) (rear)` | The rear light. | >= 0

### Only for LocoMasterV2

type | block name tag | usage | quantity
--- | --- | --- | ---
IMyShipConnector | `(train connector) (top)` | The connector used to refuel the locomotive. | 1
IMyMotorSuspension | `(train wheel) (loco)` | The wheels of the locomotive. | > 0
IMyBatteryBlock | no tag | The batteries of the locomotive. | > 0
IMyShipController | `(train control) (front) (auto)` | Optional automatic control for the locomotive's front. | 0 or 1
IMyShipController | `(train control) (front) (manual)` | Optional manual control for the locomotive's front. | 0 or 1
IMyShipController | `(train control) (rear) (auto)` | Optional automatic control for the locomotive's rear. | 0 or 1
IMyShipController | `(train control) (rear) (manual)` | Optional manual control for the locomotive's rear. | 0 or 1

### Only for LocoDisplay

type | block name tag | usage | quantity
--- | --- | --- | ---
IMyProgrammableBlock | `(loco display) (front)` or `(loco display) (rear)` | Optional PB on the locomotive grid for the matching cab. Requires PB surfaces 0 and 1. | 0 or 1 per cab

## What it does

Each script only controls blocks on the same physical grid as the programmable block (`Me.CubeGrid`).

Inter-grid commands and direction state are broadcast over IGC to the connected construct. Dedicated antennas are not required when the coupler connection is recognized by Space Engineers as a connected construct. Coupler pairing is inferred from coupled front/rear coupler positions within 2 metres; ambiguous pairings or inconsistent orientations in a loop are reported as errors.

Toggle door commands are resolved to `open` or `close` from the state of the issuing element's doors before being broadcast. This sends an absolute action to the other elements and resynchronizes them instead of independently toggling each door.

### Common to both scripts

- Handle laterals doors:
    - If run with an argument, the script will open or close the doors. Arguments are:
        argument | action
        --- | ---
        `open left` | Open the left lateral doors.
        `close left` | Close the left lateral doors.
        `open right` | Open the right lateral doors.
        `close right` | Close the right lateral doors.
        `toggle left` | Toggle the left lateral doors.
        `toggle right` | Toggle the right lateral doors.
        `open all` | Open all lateral doors.
        `close all` | Close all lateral doors.
        `toggle all` | Toggle all lateral doors.
    - Execute the received command from the other scripts on connected grids, and send it to the others scripts on connected grids, so that all the doors on the train are opened/closed at the same time.
- Handle the couplers and their associated doors:
    - If a coupler is coupled, the associated door is closed and locked.
    - If a coupler is uncoupled, the associated door is opened and unlocked.
- Handle the lights:
    - White lights use a 10 metre radius; red lights use a 1 metre radius.
    - If a coupler is uncoupled, the associated light is turned on.
    - If a coupler is coupled, the associated light is turned off.
    - If the side of the light (front or rear) is set as the active direction, the lights are set to white and long range. Otherwise, the lights are set to red and short range.
- Handle connected elements that may be reversed in the train. Two elements can be connected by their front or rear couplers. In that case, everything in the reversed element must be reversed, including the lights and the doors. The script will automatically detect if the element is reversed or not, and will reverse the lights and doors accordingly. If the active locomotive's topology path is briefly unavailable, the last valid orientation is retained for up to three seconds; it is not reused after the active locomotive changes.


### Only for LocoMasterV2

- Handle the connector:
    - If the connector is connected, the batteries are set to **Recharge**, the gas tanks are set to **Stockpile**, and the wheels are disabled.
    - If the connector is disconnected, the batteries are set to **Auto**, the gas tanks are set to **No stockpile**, and the wheels are enabled (wheels must be enabled at least 0.2 seconds before the connector is disconnected). The script is responsible to both enable the wheels and disconnect the connector, no action must be done by the player to disconnect the connector.
    - Connection and disconnection of the connector are triggered by running the programmable block with an argument:
        argument | action
        --- | ---
        `connect top` | Connect the connector.
        `disconnect top` | Disconnect the connector.
        `toggle top` | Toggle the connector.
        
- Handle the direction of the train, set by running the pb with an argument:
    - `set direction front auto` | Set the front side as active and select automatic control.
    - `set direction front manual` | Set the front side as active and select manual control.
    - `set direction rear auto` | Set the rear side as active and select automatic control.
    - `set direction rear manual` | Set the rear side as active and select manual control.
    - `unset direction` | Unset the active direction and disable all locomotive control blocks.
    - The active direction is used to set the lights.
    - If a matching control block is configured, the active locomotive enables it as the main cockpit and enables thruster and wheel control. All other control blocks on that locomotive are disabled.
    - Only one side can be set as the active direction at a time. If the active direction is not set, the lights are set to red and short range on both sides.
    - If there are multiple locomotives on the train, the last one to set the active direction will control the train and set the lights on the whole train. The other locomotives may override the active direction, replacing the previous one. The active direction, control mode, and active locomotive are stored in each locomotive's programmable block storage so that they are preserved when the train is unloaded and reloaded. If the active locomotive is removed from the train, the active direction, mode, and locomotive are reset, and the lights are set to red and short range on both sides.
- `LocoMasterV2` sends the active controller, direction, mode, door states, and ordered train composition to displays on its locomotive grid every ten ticks. Displays are optional and do not affect locomotive control.
- Each `LocoDisplay` PB renders its cab on surface 0 and the train diagram on surface 1. Its `(front)` or `(rear)` tag selects the matching control-seat side, and it reads speed locally from the matching-side controller using the active control mode. The full-width display composition uses `L`, `P`, and `C`; current/next speed limits and distance show as unavailable until a source is connected.
- Each locomotive exposes its current ordered train composition through `TrainComposition`, a `List<TrainUnitType>` containing `Locomotive`, `Passenger`, and `Cargo` entries. The list is rebuilt from the connected coupler topology as reports arrive; a change must remain stable for two seconds before it is displayed, preventing brief topology gaps during movement from removing units. Units are updated when attached or detached.
- `PassengerWagonMaster` and `CargoWagonMaster` share the wagon behavior of `WagonMasterV2`; their beacon reports distinguish passenger and cargo units when locomotives build the composition list.


## Coding and display conventions
z
Output messages are written to the programmable block's `Echo` output and to the programmable block's built-in screen. It is recommended to create a function `Report` to write messages to both outputs, and to use it for all messages.

The entire codebase must be in english, including comments, variable names, and function names.

Scripts will be minified, so it is recommended tu use meaningful variable names, and to avoid using abbreviations.

Scripts must be compatible with the C# 6 programmable block API, and must not use any external libraries.

Optimisation of execution is a priority, a script must take the least amount of time possible to execute.

The detections of blocks must be done at the initialisation of the script, and not at each execution of the `Main` function. The blocks must be stored in variables, and not searched for at each execution of the `Main` function.

## Useful informations

### Error cases

If a required block is not found, the script will report an error message to the `Echo` output and to the programmable block's built-in screen. The script will stop executing. It must be restarted after the missing block is added to the grid.

If more blocks than expected are found, the script will report a warning message to the `Echo` output and to the programmable block's built-in screen. The script will stop executing. It must be restarted after the extra blocks are removed from the grid, or renamed.


### Coupler (IMyTerminalBlock) methods and properties

> The coupler is a modded block, so the methods and properties are not available in the Space Engineers API. That's why we have to use the `IMyTerminalBlock` interface to access them.

#### Propriétés
- OnOff  [Type: Boolean]
- ShowInTerminal  [Type: Boolean]
- ShowInInventory  [Type: Boolean]
- ShowInToolbarConfig  [Type: Boolean]
- Name  [Type: StringBuilder]
- ShowOnHUD  [Type: Boolean]
- Content  [Type: Int64]
- ScriptForegroundColor  [Type: Color]
- ScriptBackgroundColor  [Type: Color]
- Font  [Type: Int64]
- FontSize  [Type: Single]
- FontColor  [Type: Color]
- alignment  [Type: Int64]
- TextPaddingSlider  [Type: Single]
- BackgroundColor  [Type: Color]
- ChangeIntervalSlider  [Type: Single]
- PreserveAspectRatio  [Type: Boolean]
- MagRail_Height  [Type: Single]
- MagRail_Yaw  [Type: Single]
- MagRail_Pitch  [Type: Single]
- MagRail_Roll  [Type: Single]
- MagRail_Branch  [Type: Int64]
- MagRail_Flipped  [Type: Boolean]
- CouplingDevice_Coupled  [Type: Boolean]
- CouplingDevice_HasCandidate  [Type: Boolean]
- CouplingDevice_AutoCouple  [Type: Boolean]
- CouplingDevice_MergeGrids  [Type: Boolean]
- CouplingDevice_SharePower  [Type: Boolean]
- CouplingDevice_ShareMass  [Type: Boolean]
- CouplingDevice_Arm  [Type: Single]
- CouplingDevice_Strength  [Type: Single]
- MagRail_ApSpeed  [Type: Single]
- MagRail_ApAccel  [Type: Single]
- MagRail_ApBrake  [Type: Single]
- MagRail_ApLateral  [Type: Single]
- MagRail_ApPark  [Type: Boolean]
- MagRail_ApPrecise  [Type: Boolean]
- MagRail_ApForward  [Type: Boolean]
- MagRail_ApShowGps  [Type: Boolean]

#### Méthodes
- OnOff  (Commuter le bloc On/Off)
- OnOff_On  (Commuter le bloc On)
- OnOff_Off  (Commuter le bloc Off)
- ShowOnHUD  (Afficher sur l'ATH On/Off)
- ShowOnHUD_On  (Afficher sur l'ATH On)
- ShowOnHUD_Off  (Afficher sur l'ATH Off)
- IncreaseFontSize  (Augmenter Taille de police)
- DecreaseFontSize  (Diminuer Taille de police)
- IncreaseTextPaddingSlider  (Augmenter Remplissage de texte)
- DecreaseTextPaddingSlider  (Diminuer Remplissage de texte)
- IncreaseChangeIntervalSlider  (Augmenter Temps de rafraîchissement)
- DecreaseChangeIntervalSlider  (Diminuer Temps de rafraîchissement)
- PreserveAspectRatio  (Conserver le rapport d'image On/Off)
- MagRail_HeightUp  (Rail height +)
- MagRail_HeightDown  (Rail height -)
- MagRail_BranchLeft  (Branch: left)
- MagRail_BranchCenter  (Branch: center)
- MagRail_BranchRight  (Branch: right)
- MagRail_BranchNext  (Branch: next)
- CouplingDevice_ActionCouple  (Couple)
- CouplingDevice_ActionDecouple  (Decouple)
- CouplingDevice_ActionToggleCouple  (Couple/Decouple)
- CouplingDevice_ActionToggleAuto  (Auto-couple On/Off)
- CouplingDevice_ActionToggleMerge  (Merge grids On/Off)
- CouplingDevice_ActionTogglePower  (Share power On/Off)
- CouplingDevice_ActionToggleMass  (Share mass On/Off)
- CouplingDevice_ActionArmIncrease  (Increase arm)
- CouplingDevice_ActionArmDecrease  (Decrease arm)
- MagRail_ApSpeedSet  (Set Max speed)
- MagRail_ApAccelSet  (Set Acceleration)
- MagRail_ApBrakeSet  (Set Braking)
- MagRail_ApLateralSet  (Set Max side force in curves)
- MagRail_ApGoTo  (Go to station...)
- MagRail_ApGoNext  (Go to the next station)
- MagRail_ApParkAction  (Park on arrival on/off)
- MagRail_ApParkOn  (Park on arrival on)
- MagRail_ApParkOff  (Park on arrival off)
- MagRail_ApPreciseAction  (Precise stop on/off)
- MagRail_ApPreciseOn  (Precise stop on)
- MagRail_ApPreciseOff  (Precise stop off)
- MagRail_ApForwardAction  (Forward only on/off)
- MagRail_ApForwardOn  (Forward only on)
- MagRail_ApForwardOff  (Forward only off)
- MagRail_ApStopAction  (Stop autopilot)
- MagRail_ApRememberAction  (Remember station here)
