using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        private readonly List<IMyShipConnector> _connectors = new List<IMyShipConnector>();
        private readonly List<IMyMotorSuspension> _wheels = new List<IMyMotorSuspension>();
        private readonly List<IMyBatteryBlock> _batteries = new List<IMyBatteryBlock>();
        private readonly List<IMyGasTank> _gasTanks = new List<IMyGasTank>();
        private bool _disconnectPending;
        private bool _disconnectIssued;
        private double _disconnectRequestedAt;

        public Program()
        {
            InitializeCommon(true);
            if (_fatal)
                return;

            FindTaggedBlocks("(train connector) (top)", _connectors);
            FindTaggedBlocks("(train wheel) (loco)", _wheels);
            GridTerminalSystem.GetBlocksOfType(_batteries, block => block.CubeGrid == Me.CubeGrid);
            GridTerminalSystem.GetBlocksOfType(_gasTanks, block => block.CubeGrid == Me.CubeGrid);

            ValidateBlockCount("top connector", _connectors.Count, 1, 1);
            ValidateBlockCount("locomotive wheels", _wheels.Count, 1, -1);
            ValidateBlockCount("batteries", _batteries.Count, 1, -1);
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
            UpdateCommonOutputs();
            Runtime.UpdateFrequency = _disconnectPending ? UpdateFrequency.Update1 : UpdateFrequency.Update100;
            EndCommonRun();
        }

        private void HandleLocomotiveCommand(string argument)
        {
            string command = argument.Trim(); 

            if (string.Equals(command, "set direction front", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(1);
                Report("Active train direction set to front.");
                return;
            }

            if (string.Equals(command, "set direction rear", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(-1);
                Report("Active train direction set to rear.");
                return;
            }

            if (string.Equals(command, "unset direction", StringComparison.OrdinalIgnoreCase))
            {
                SetActiveDirection(0);
                Report("Active train direction unset.");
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
