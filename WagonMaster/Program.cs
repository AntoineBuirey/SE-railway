using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using VRage;
using VRage.Collections;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame.Utilities;
using VRage.Game.ObjectBuilders.Definitions;
using VRageMath;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        private static readonly PairConfiguration[] PairConfigurations =
        {
            new PairConfiguration("Side 1", "(train coupler) (side 1)", "(train door) (side 1)"),
            new PairConfiguration("Side 2", "(train coupler) (side 2)", "(train door) (side 2)")
        };

        private class PairConfiguration
        {
            public readonly string Name;
            public readonly string CouplerName;
            public readonly string DoorName;

            public PairConfiguration(string name, string couplerName, string doorName)
            {
                Name = name;
                CouplerName = couplerName;
                DoorName = doorName;
            }
        }

        private class DoorCouplerPair
        {
            public string Name;
            public IMyTerminalBlock Coupler;
            public IMyDoor Door;
            public bool WasCoupled;
            public bool InitializationComplete;
        }

        private readonly List<DoorCouplerPair> pairs = new List<DoorCouplerPair>();
        private readonly List<IMyBatteryBlock> wagonBatteries = new List<IMyBatteryBlock>();
        private readonly List<string> initializationMessages = new List<string>();
        private readonly StringBuilder statusOutput = new StringBuilder();
        private IMyTextSurface programmableBlockScreen;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            programmableBlockScreen = Me.GetSurface(0);
            programmableBlockScreen.ContentType = ContentType.TEXT_AND_IMAGE;
            InitializeWagon();
        }

        private void InitializeWagon()
        {
            pairs.Clear();
            wagonBatteries.Clear();
            initializationMessages.Clear();

            var couplers = new List<IMyTerminalBlock>();
            GridTerminalSystem.GetBlocksOfType<IMyTerminalBlock>(couplers, block =>
                block.CubeGrid == Me.CubeGrid);

            var doors = new List<IMyDoor>();
            GridTerminalSystem.GetBlocksOfType<IMyDoor>(doors, block =>
                block.CubeGrid == Me.CubeGrid);

            GridTerminalSystem.GetBlocksOfType<IMyBatteryBlock>(wagonBatteries, battery =>
                battery.CubeGrid == Me.CubeGrid);

            foreach (var configuration in PairConfigurations)
            {
                var coupler = couplers.FirstOrDefault(block =>
                    block.CustomName == configuration.CouplerName);
                var door = doors.FirstOrDefault(block =>
                    block.CustomName == configuration.DoorName);

                if (coupler == null || door == null)
                {
                    var missingBlocks = new List<string>();
                    if (coupler == null)
                    {
                        missingBlocks.Add("coupler '" + configuration.CouplerName + "'");
                    }
                    if (door == null)
                    {
                        missingBlocks.Add("door '" + configuration.DoorName + "'");
                    }

                    initializationMessages.Add(configuration.Name + ": missing " +
                        string.Join(" and ", missingBlocks.ToArray()) + ".");
                    continue;
                }

                pairs.Add(new DoorCouplerPair
                {
                    Name = configuration.Name,
                    Coupler = coupler,
                    Door = door
                });
            }
        }

        public void Main(string argument, UpdateType updateSource)
        {
            statusOutput.Clear();

            if (pairs.Count == 0)
            {
                InitializeWagon();
            }

            if (pairs.Count == 0)
            {
                Report("Warning: no complete door/coupler pairs were found on this wagon.");
            }
            else
            {
                Report("Active wagon: " + pairs.Count + " door/coupler pair(s).");
            }

            foreach (var message in initializationMessages)
            {
                Report("Warning: " + message);
            }

            foreach (var pair in pairs)
            {
                bool isCoupled = pair.Coupler.GetValue<bool>("CouplingDevice_Coupled");

                if (!pair.InitializationComplete)
                {
                    pair.WasCoupled = !isCoupled;
                    pair.InitializationComplete = true;
                }

                if (isCoupled != pair.WasCoupled)
                {
                    pair.Door.Enabled = true;
                    if (isCoupled)
                    {
                        pair.Door.OpenDoor();
                    }
                    else
                    {
                        pair.Door.CloseDoor();
                    }
                    pair.WasCoupled = isCoupled;
                }

                if (!isCoupled && pair.Door.Status == DoorStatus.Closed && pair.Door.Enabled)
                {
                    pair.Door.Enabled = false;
                }

                Report(pair.Name + ": " +
                    (isCoupled ? "COUPLED (open)" : "UNCOUPLED (locked)"));
            }

            DisplayWagonBatteryCharge();
            programmableBlockScreen.WriteText(statusOutput.ToString(), false);
        }

        private void DisplayWagonBatteryCharge()
        {
            if (wagonBatteries.Count == 0)
            {
                Report("Wagon battery charge: no batteries found on this grid.");
                return;
            }

            double totalStoredPower = wagonBatteries.Sum(battery => (double)battery.CurrentStoredPower);
            double totalCapacity = wagonBatteries.Sum(battery => (double)battery.MaxStoredPower);

            if (totalCapacity <= 0)
            {
                Report("Wagon battery charge: unavailable.");
                return;
            }

            double chargePercentage = totalStoredPower / totalCapacity * 100;
            Report("Wagon battery charge: " + chargePercentage.ToString("F1") + "%");
            Report(wagonBatteries.Count + " batteries on this grid.");
        }

        private void Report(string message)
        {
            Echo(message);
            statusOutput.AppendLine(message);
        }
    }
}
