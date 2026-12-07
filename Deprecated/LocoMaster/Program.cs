using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using System;
using System.Collections.Generic;
using System.Text;
using VRage.Game.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        private const string ConnectorTag = "(top connector)";
        private const string EngineTag = "(loco engine)";
        private readonly List<IMyShipConnector> connectors = new List<IMyShipConnector>();
        private readonly List<IMyMotorSuspension> engines = new List<IMyMotorSuspension>();
        private readonly List<IMyBatteryBlock> batteries = new List<IMyBatteryBlock>();
        private readonly List<IMyGasTank> hydrogenTanks = new List<IMyGasTank>();
        private readonly StringBuilder statusOutput = new StringBuilder();
        private IMyTextSurface programmableBlockScreen;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update100;
            programmableBlockScreen = Me.GetSurface(0);
            programmableBlockScreen.ContentType = ContentType.TEXT_AND_IMAGE;
        }

        public void Save()
        {
        }

        public void Main(string argument, UpdateType updateSource)
        {
            statusOutput.Clear();
            connectors.Clear();
            GridTerminalSystem.GetBlocksOfType(connectors, connector =>
                connector.CubeGrid == Me.CubeGrid &&
                connector.CustomName.IndexOf(ConnectorTag, StringComparison.OrdinalIgnoreCase) >= 0);

            if (connectors.Count == 0)
            {
                Report("No same-grid connector named with " + ConnectorTag + " was found.");
                programmableBlockScreen.WriteText(statusOutput.ToString(), false);
                return;
            }

            bool connected = connectors[0].Status == MyShipConnectorStatus.Connected;
            string command = argument.Trim();
            bool disconnectRequested = false;

            if (string.Equals(command, "connect", StringComparison.OrdinalIgnoreCase))
            {
                connectors[0].Connect();
                Report("Connect command sent.");
            }
            else if (string.Equals(command, "disconnect", StringComparison.OrdinalIgnoreCase))
            {
                UpdateBlockStates(false);
                connectors[0].Disconnect();
                disconnectRequested = true;
                Report("Disconnect command sent.");
            }
            else if (string.Equals(command, "switch connector", StringComparison.OrdinalIgnoreCase))
            {
                if (connected)
                {
                    UpdateBlockStates(false);
                    connectors[0].Disconnect();
                    disconnectRequested = true;
                    Report("Disconnect command sent.");
                }
                else
                {
                    connectors[0].Connect();
                    Report("Connect command sent.");
                }
            }
            else if (!string.IsNullOrEmpty(command))
            {
                Report("Unknown command: " + command);
            }

            connected = connectors[0].Status == MyShipConnectorStatus.Connected;
            if (!disconnectRequested)
            {
                UpdateBlockStates(connected);
            }

            bool systemsConnected = disconnectRequested ? false : connected;
            double totalStoredPower = 0;
            double totalBatteryCapacity = 0;
            foreach (IMyBatteryBlock battery in batteries)
            {
                totalStoredPower += battery.CurrentStoredPower;
                totalBatteryCapacity += battery.MaxStoredPower;
            }

            double totalHydrogenCapacity = 0;
            double totalStoredHydrogen = 0;
            foreach (IMyGasTank tank in hydrogenTanks)
            {
                totalHydrogenCapacity += tank.Capacity;
                totalStoredHydrogen += tank.Capacity * tank.FilledRatio;
            }

            Report(connected ? "Connector: Connected" : "Connector: Disconnected");
            Report("Loco engines: " + (systemsConnected ? "Off" : "On") +
                " (" + engines.Count + " found)");
            Report("Battery mode: " + (systemsConnected ? "Recharge" : "Auto"));
            if (batteries.Count == 0)
            {
                Report("Battery charge: No batteries found.");
            }
            else if (totalBatteryCapacity > 0)
            {
                double chargePercentage = totalStoredPower / totalBatteryCapacity * 100;
                Report("Average battery charge: " + chargePercentage.ToString("F1") + "% (" +
                    totalStoredPower.ToString("F2") + " / " + totalBatteryCapacity.ToString("F2") + " MWh)");
            }
            else
            {
                Report("Battery charge: Unavailable.");
            }

            Report("Hydrogen stockpile: " + (systemsConnected ? "On" : "Off"));
            if (hydrogenTanks.Count == 0)
            {
                Report("Average hydrogen level: No tanks found.");
            }
            else if (totalHydrogenCapacity > 0)
            {
                double fillPercentage = totalStoredHydrogen / totalHydrogenCapacity * 100;
                Report("Average hydrogen level: " + fillPercentage.ToString("F1") + "%");
            }
            else
            {
                Report("Average hydrogen level: Unavailable.");
            }

            programmableBlockScreen.WriteText(statusOutput.ToString(), false);
        }

        private void UpdateBlockStates(bool connected)
        {
            engines.Clear();
            GridTerminalSystem.GetBlocksOfType(engines, engine =>
                engine.CubeGrid == Me.CubeGrid &&
                engine.CustomName.IndexOf(EngineTag, StringComparison.OrdinalIgnoreCase) >= 0);
            foreach (IMyMotorSuspension engine in engines)
            {
                engine.Enabled = !connected;
            }

            batteries.Clear();
            GridTerminalSystem.GetBlocksOfType(batteries, battery => battery.CubeGrid == Me.CubeGrid);
            foreach (IMyBatteryBlock battery in batteries)
            {
                battery.ChargeMode = connected ? ChargeMode.Recharge : ChargeMode.Auto;
            }

            hydrogenTanks.Clear();
            GridTerminalSystem.GetBlocksOfType(hydrogenTanks, tank => tank.CubeGrid == Me.CubeGrid);
            foreach (IMyGasTank tank in hydrogenTanks)
            {
                tank.Stockpile = connected;
            }
        }

        private void Report(string message)
        {
            Echo(message);
            statusOutput.AppendLine(message);
        }
    }
}
