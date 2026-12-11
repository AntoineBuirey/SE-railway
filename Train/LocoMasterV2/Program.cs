using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        private readonly List<IMyShipConnector> _connectors = new List<IMyShipConnector>();
        private readonly List<IMyMotorSuspension> _wheels = new List<IMyMotorSuspension>();
        private readonly List<IMyBatteryBlock> _batteries = new List<IMyBatteryBlock>();
        private readonly List<IMyGasTank> _gasTanks = new List<IMyGasTank>();
        private readonly List<IMyShipController> _frontAutoControllers = new List<IMyShipController>();
        private readonly List<IMyShipController> _frontManualControllers = new List<IMyShipController>();
        private readonly List<IMyShipController> _rearAutoControllers = new List<IMyShipController>();
        private readonly List<IMyShipController> _rearManualControllers = new List<IMyShipController>();
        private bool _disconnectPending;
        private bool _disconnectIssued;
        private double _disconnectRequestedAt;

        public Program()
        {
            IMyTextSurface displaySurface = Me.GetSurface(0);
            displaySurface.ContentType = ContentType.TEXT_AND_IMAGE;
            displaySurface.Font = "Monospace";
            displaySurface.FontSize = 0.8f;
            displaySurface.Alignment = TextAlignment.LEFT;
            _loadProgramState = LoadDirectionState;
            _saveProgramState = SaveDirectionState;
            _appendProgramDisplay = AppendLocomotiveDisplay;
            InitializeCommon(true);
            if (_fatal)
                return;

            FindTaggedBlocks(_connectors,             BlockTags.TrainConnector, BlockTags.Top);
            FindTaggedBlocks(_wheels,                 BlockTags.TrainWheel,     BlockTags.Loco);
            FindTaggedBlocks(_frontAutoControllers,   BlockTags.TrainControl,   BlockTags.Front, BlockTags.Auto);
            FindTaggedBlocks(_frontManualControllers, BlockTags.TrainControl,   BlockTags.Front, BlockTags.Manual);
            FindTaggedBlocks(_rearAutoControllers,    BlockTags.TrainControl,   BlockTags.Rear,  BlockTags.Auto);
            FindTaggedBlocks(_rearManualControllers,  BlockTags.TrainControl,   BlockTags.Rear,  BlockTags.Manual);

            GridTerminalSystem.GetBlocksOfType(_batteries, block => block.CubeGrid == Me.CubeGrid);
            GridTerminalSystem.GetBlocksOfType(_gasTanks, block => block.CubeGrid == Me.CubeGrid);

            ValidateBlockCount("top connector", _connectors.Count, 1, 1);
            ValidateBlockCount("locomotive wheels", _wheels.Count, 1, -1);
            ValidateBlockCount("batteries", _batteries.Count, 1, -1);
            ValidateBlockCount("front automatic control seats", _frontAutoControllers.Count, 0, 1);
            ValidateBlockCount("front manual control seats", _frontManualControllers.Count, 0, 1);
            ValidateBlockCount("rear automatic control seats", _rearAutoControllers.Count, 0, 1);
            ValidateBlockCount("rear manual control seats", _rearManualControllers.Count, 0, 1);
            if (_fatal)
                StopForConfigurationError();
        }

        public void Save()
        {
        }

        public void Main(string argument, UpdateType updateSource)
        {
            if (_fatal)
                return;

            BeginCommonRun();

            if (!string.IsNullOrWhiteSpace(argument))
            {
                if (!TryExecuteDoorCommand(argument, true))
                    HandleLocomotiveCommand(argument);
            }

            ProcessPendingDisconnect();
            UpdateConnectorState();
            UpdateControlState();
            UpdateCommonOutputs();
            Runtime.UpdateFrequency = _disconnectPending ? UpdateFrequency.Update1 : UpdateFrequency.Update100;
            EndCommonRun();
        }

        /// <summary>
        /// Handle locomotive-specific commands, including direction selection and top connector control.
        /// </summary>
        /// <param name="argument">The command argument to process.</param>
        private void HandleLocomotiveCommand(string argument)
        {
            string command = argument.Trim(); 

            if (string.Equals(command, "set direction front auto", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(1, TrainControlMode.Auto);
                ReportDirectionSelection(1, TrainControlMode.Auto, _frontAutoControllers.Count > 0);
                return;
            }

            if (string.Equals(command, "set direction front manual", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(1, TrainControlMode.Manual);
                ReportDirectionSelection(1, TrainControlMode.Manual, _frontManualControllers.Count > 0);
                return;
            }

            if (string.Equals(command, "set direction rear auto", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(-1, TrainControlMode.Auto);
                ReportDirectionSelection(-1, TrainControlMode.Auto, _rearAutoControllers.Count > 0);
                return;
            }

            if (string.Equals(command, "set direction rear manual", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(-1, TrainControlMode.Manual);
                ReportDirectionSelection(-1, TrainControlMode.Manual, _rearManualControllers.Count > 0);
                return;
            }

            if (string.Equals(command, "unset direction", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(0, TrainControlMode.None);
                Report("Active train direction unset.");
                return;
            }

            if (command.StartsWith("set direction ", StringComparison.OrdinalIgnoreCase))
            {
                Report("ERROR: Specify direction and mode: set direction <front|rear> <auto|manual>.");
                return;
            }

            if (string.Equals(command, "connect top", StringComparison.OrdinalIgnoreCase))
            {
                ConnectTop();
                return;
            }

            if (string.Equals(command, "disconnect top", StringComparison.OrdinalIgnoreCase))
            {
                DisconnectTop();
                return;
            }

            if (string.Equals(command, "toggle top", StringComparison.OrdinalIgnoreCase))
            {
                if (_connectors[0].Status == MyShipConnectorStatus.Connected)
                    DisconnectTop();
                else
                    ConnectTop();
                return;
            }

            Report("ERROR: Unknown command '" + command + "'.");
        }

        /// <summary>
        /// Makes this locomotive the active controller and broadcasts its selected direction and mode.
        /// </summary>
        /// <param name="direction">The selected local direction: 1 for front, -1 for rear, or 0 to unset.</param>
        /// <param name="controlMode">The selected automatic or manual mode.</param>
        private void SetActiveDirection(int direction, TrainControlMode controlMode)
        {
            long revision = DateTime.UtcNow.Ticks;
            if (revision <= _directionRevision)
                revision = _directionRevision + 1;

            _activeControllerId = Me.EntityId;
            _activeDirection = direction;
            _activeControlMode = controlMode;
            _directionRevision = revision;
            if (direction == 0)
            {
                _hasControllerHeartbeat = false;
                BroadcastDirectionState();
                _activeControllerId = 0;
                SaveDirectionState();
            }
            else
            {
                _lastControllerHeartbeat = _elapsedSeconds;
                _hasControllerHeartbeat = true;
                _nextDirectionHeartbeat = _elapsedSeconds + 1.0;
                SaveDirectionState();
                BroadcastDirectionState();
            }
            RefreshTopology();
        }

        /// <summary>
        /// Reports the selected direction and warns when its optional control block is not configured.
        /// </summary>
        /// <param name="direction">The selected local direction.</param>
        /// <param name="controlMode">The selected control mode.</param>
        /// <param name="hasController">Whether the matching control block exists.</param>
        private void ReportDirectionSelection(int direction, TrainControlMode controlMode, bool hasController)
        {
            string side = direction == 1 ? "front" : "rear";
            string mode = controlMode == TrainControlMode.Auto ? "auto" : "manual";
            if (hasController)
                Report("Active train direction set to " + side + " " + mode + ".");
            else
                Report("WARNING: Direction set to " + side + " " + mode +
                    ", but no matching control block is configured.");
        }

        /// <summary>
        /// Loads the active locomotive, direction, and mode, migrating earlier saved state if needed.
        /// </summary>
        private void LoadDirectionState()
        {
            if (string.IsNullOrWhiteSpace(Storage))
                return;

            string[] values = Storage.Split('|');
            long controllerId;
            int direction;
            int controlMode = (int)TrainControlMode.None;
            long revision;
            bool legacyState = values.Length == 4 && values[0] == "TrainStateV2";
            bool currentState = values.Length == 5 && values[0] == "TrainStateV3";
            if ((!legacyState && !currentState) ||
                !long.TryParse(values[1], out controllerId) ||
                !int.TryParse(values[2], out direction) ||
                (currentState && !int.TryParse(values[3], out controlMode)) ||
                !long.TryParse(values[legacyState ? 3 : 4], out revision) ||
                (direction != 0 && direction != 1 && direction != -1) ||
                controlMode < (int)TrainControlMode.None ||
                controlMode > (int)TrainControlMode.Manual ||
                (direction == 0 && controlMode != (int)TrainControlMode.None) ||
                (direction != 0 && controllerId <= 0) ||
                controllerId < 0)
            {
                Report("WARNING: Invalid saved direction state; it will be reset.");
                Storage = string.Empty;
                return;
            }

            if (direction == 0)
                controllerId = 0;

            _activeControllerId = controllerId;
            _activeDirection = direction;
            _activeControlMode = (TrainControlMode)controlMode;
            _directionRevision = revision;
            if (legacyState || direction == 0)
                SaveDirectionState();
            if (controllerId == Me.EntityId)
            {
                _hasControllerHeartbeat = true;
                _lastControllerHeartbeat = _elapsedSeconds;
            }
        }

        /// <summary>
        /// Saves the active locomotive, direction, mode, and revision to programmable block storage.
        /// </summary>
        private void SaveDirectionState()
        {
            Storage = string.Join("|", new[]
            {
                "TrainStateV3",
                _activeControllerId.ToString(),
                _activeDirection.ToString(),
                ((int)_activeControlMode).ToString(),
                _directionRevision.ToString()
            });
        }

        /// <summary>
        /// Appends the locomotive status and lateral-door states to the programmable block display.
        /// </summary>
        /// <param name="display">The display text being composed by the shared output handler.</param>
        private void AppendLocomotiveDisplay(StringBuilder display)
        {
            bool active = _activeControllerId == Me.EntityId && _activeDirection != 0;
            display.Append("LOCOMOTIVE: ");
            display.AppendLine(active ? "ACTIVE" : "INACTIVE");
            display.Append("DIRECTION: ");
            display.AppendLine(active
                ? (_activeDirection == 1 ? "FRONT" : "REAR") + " / " +
                    (_activeControlMode == TrainControlMode.Auto ? "AUTO" :
                        _activeControlMode == TrainControlMode.Manual ? "MANUAL" : "NO MODE")
                : "NONE");

            string leftStatus = "LEFT: " + GetDoorGroupStatus(_leftDoors);
            string rightStatus = "RIGHT: " + GetDoorGroupStatus(_rightDoors);
            display.Append(leftStatus.PadRight(18));
            display.AppendLine(rightStatus);
        }

        /// <summary>
        /// Summarizes the current state of a lateral door group.
        /// </summary>
        /// <param name="doors">The doors whose state is summarized.</param>
        /// <returns>OPEN, CLOSED, MOVING, or MIXED according to their current statuses.</returns>
        private static string GetDoorGroupStatus(List<IMyDoor> doors)
        {
            bool allOpen = doors.Count > 0;
            bool allClosed = doors.Count > 0;
            bool moving = false;

            for (int i = 0; i < doors.Count; i++)
            {
                DoorStatus status = doors[i].Status;
                allOpen &= status == DoorStatus.Open;
                allClosed &= status == DoorStatus.Closed;
                moving |= status == DoorStatus.Opening || status == DoorStatus.Closing;
            }

            if (allOpen)
                return "OPEN";
            if (allClosed)
                return "CLOSED";
            return moving ? "MOVING" : "MIXED";
        }

        /// <summary>
        /// Enables only the control block matching this locomotive's active side and control mode.
        /// </summary>
        private void UpdateControlState()
        {
            bool active = _activeControllerId == Me.EntityId && _activeDirection != 0;
            bool front = active && _activeDirection == 1;
            bool rear = active && _activeDirection == -1;

            SetControllerState(
                _frontAutoControllers,
                front && _activeControlMode == TrainControlMode.Auto);
            SetControllerState(
                _frontManualControllers,
                front && _activeControlMode == TrainControlMode.Manual);
            SetControllerState(
                _rearAutoControllers,
                rear && _activeControlMode == TrainControlMode.Auto);
            SetControllerState(
                _rearManualControllers,
                rear && _activeControlMode == TrainControlMode.Manual);
        }

        /// <summary>
        /// Configures the main-cockpit, thruster, and wheel-control flags for a controller group.
        /// </summary>
        /// <param name="controllers">The optional controllers to configure.</param>
        /// <param name="enabled">Whether these controllers should control the locomotive.</param>
        private static void SetControllerState(List<IMyShipController> controllers, bool enabled)
        {
            for (int i = 0; i < controllers.Count; i++)
            {
                controllers[i].IsMainCockpit = enabled;
                controllers[i].ControlThrusters = enabled;
                controllers[i].ControlWheels = enabled;
            }
        }

        private void ConnectTop()
        {
            IMyShipConnector connector = _connectors[0];
            if (_disconnectPending)
            {
                if (_disconnectIssued)
                {
                    Report("ERROR: Top connector disconnection has already been requested.");
                    return;
                }

                _disconnectPending = false;
                _disconnectIssued = false;
                Report("Pending disconnection cancelled.");
            }

            if (connector.Status == MyShipConnectorStatus.Connected)
            {
                Report("Top connector is already connected.");
                return;
            }

            if (connector.Status != MyShipConnectorStatus.Connectable)
            {
                Report("ERROR: Top connector is not connectable.");
                return;
            }

            connector.Connect();
            Report("Connecting top connector.");
        }

        private void DisconnectTop()
        {
            IMyShipConnector connector = _connectors[0];
            if (_disconnectPending)
            {
                Report("Top connector disconnection is already pending.");
                return;
            }

            if (connector.Status != MyShipConnectorStatus.Connected)
            {
                Report("Top connector is not connected.");
                return;
            }

            _disconnectPending = true;
            _disconnectIssued = false;
            _disconnectRequestedAt = _elapsedSeconds;
            ApplyDisconnectedSettings();
            Report("Wheels enabled. Disconnecting in 0.2 seconds.");
        }

        private void ProcessPendingDisconnect()
        {
            if (!_disconnectPending)
                return;

            IMyShipConnector connector = _connectors[0];
            if (connector.Status != MyShipConnectorStatus.Connected)
            {
                _disconnectPending = false;
                _disconnectIssued = false;
                return;
            }

            if (!_disconnectIssued && _elapsedSeconds - _disconnectRequestedAt >= 0.2)
            {
                connector.Disconnect();
                _disconnectIssued = true;
                Report("Top connector disconnection requested.");
            }
            else if (_disconnectIssued && _elapsedSeconds - _disconnectRequestedAt >= 2.0)
            {
                _disconnectPending = false;
                _disconnectIssued = false;
                Report("ERROR: Top connector did not disconnect.");
            }
        }

        private void UpdateConnectorState()
        {
            if (_disconnectPending)
            {
                ApplyDisconnectedSettings();
            }
            else if (_connectors[0].Status == MyShipConnectorStatus.Connected)
            {
                for (int i = 0; i < _batteries.Count; i++)
                    _batteries[i].ChargeMode = ChargeMode.Recharge;
                for (int i = 0; i < _gasTanks.Count; i++)
                    _gasTanks[i].Stockpile = true;
                for (int i = 0; i < _wheels.Count; i++)
                    _wheels[i].Enabled = false;
            }
            else
            {
                ApplyDisconnectedSettings();
            }
        }

        private void ApplyDisconnectedSettings()
        {
            for (int i = 0; i < _batteries.Count; i++)
                _batteries[i].ChargeMode = ChargeMode.Auto;
            for (int i = 0; i < _gasTanks.Count; i++)
                _gasTanks[i].Stockpile = false;
            for (int i = 0; i < _wheels.Count; i++)
                _wheels[i].Enabled = true;
        }

    }
}
