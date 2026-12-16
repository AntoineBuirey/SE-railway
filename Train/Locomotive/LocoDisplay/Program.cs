using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        private const double MasterStateTimeout = 2.0;
        private readonly List<IMyShipController> _frontAutoControllers = new List<IMyShipController>();
        private readonly List<IMyShipController> _frontManualControllers = new List<IMyShipController>();
        private readonly List<IMyShipController> _rearAutoControllers = new List<IMyShipController>();
        private readonly List<IMyShipController> _rearManualControllers = new List<IMyShipController>();
        private readonly List<TrainUnitType> _composition = new List<TrainUnitType>();
        private IMyBroadcastListener _displayListener;
        private Display _display;
        private bool _fatal;
        private bool _isFront;
        private bool _hasMasterState;
        private long _masterProgramId;
        private long _activeControllerId;
        private int _direction;
        private int _controlMode;
        private bool _leftDoorsOpen;
        private bool _rightDoorsOpen;
        private double _elapsedSeconds;
        private double _lastMasterStateTime;

        public Program()
        {
            bool hasFrontTag = HasTag(Me, BlockTags.Front);
            bool hasRearTag = HasTag(Me, BlockTags.Rear);
            if (!HasTag(Me, BlockTags.LocoDisplay) || hasFrontTag == hasRearTag)
            {
                Echo("ERROR: Name this PB with (loco display) and exactly one of (front) or (rear).");
                _fatal = true;
                Runtime.UpdateFrequency = UpdateFrequency.None;
                return;
            }

            if (Me.SurfaceCount < 2)
            {
                Echo("ERROR: LocoDisplay requires surfaces 0 and 1 on its PB.");
                _fatal = true;
                Runtime.UpdateFrequency = UpdateFrequency.None;
                return;
            }

            _isFront = hasFrontTag;
            _display = new Display(Me);
            FindTaggedBlocks(_frontAutoControllers, BlockTags.TrainControl, BlockTags.Front, BlockTags.Auto);
            FindTaggedBlocks(_frontManualControllers, BlockTags.TrainControl, BlockTags.Front, BlockTags.Manual);
            FindTaggedBlocks(_rearAutoControllers, BlockTags.TrainControl, BlockTags.Rear, BlockTags.Auto);
            FindTaggedBlocks(_rearManualControllers, BlockTags.TrainControl, BlockTags.Rear, BlockTags.Manual);
            _displayListener = IGC.RegisterBroadcastListener("TrainMasterV2");
            Runtime.UpdateFrequency = UpdateFrequency.Update1;
        }

        public void Save()
        {
        }

        public void Main(string argument, UpdateType updateSource)
        {
            if (_fatal)
                return;

            _elapsedSeconds += Runtime.TimeSinceLastRun.TotalSeconds;
            ReceiveDisplayState();

            bool stateIsFresh = _hasMasterState &&
                _elapsedSeconds - _lastMasterStateTime <= MasterStateTimeout;
            bool locoActive = stateIsFresh &&
                _activeControllerId == _masterProgramId && _direction != 0;
            string direction = stateIsFresh && _direction == 1 ? "FRONT" :
                stateIsFresh && _direction == -1 ? "REAR" : "NONE";
            bool modeAuto = stateIsFresh && _controlMode == 1;
            if (!stateIsFresh)
                _composition.Clear();

            _display.Update(
                locoActive,
                _isFront,
                modeAuto,
                direction,
                stateIsFresh && _leftDoorsOpen,
                stateIsFresh && _rightDoorsOpen,
                GetCurrentSpeed(),
                -1,
                -1,
                -1,
                _composition);
        }

        private void ReceiveDisplayState()
        {
            while (_displayListener.HasPendingMessage)
            {
                MyIGCMessage message = _displayListener.AcceptMessage();
                if (message.Source == Me.EntityId)
                    continue;

                string payload = message.Data as string;
                if (string.IsNullOrEmpty(payload))
                    continue;

                string[] values = payload.Split('|');
                long gridId;
                long activeControllerId;
                int direction;
                int controlMode;
                bool leftDoorsOpen;
                bool rightDoorsOpen;
                if (values.Length != 8 || values[0] != "LD1" ||
                    !long.TryParse(values[1], out gridId) || gridId != Me.CubeGrid.EntityId ||
                    !long.TryParse(values[2], out activeControllerId) ||
                    !int.TryParse(values[3], out direction) ||
                    (direction != -1 && direction != 0 && direction != 1) ||
                    !int.TryParse(values[4], out controlMode) || controlMode < 0 || controlMode > 2 ||
                    !TryParseFlag(values[5], out leftDoorsOpen) ||
                    !TryParseFlag(values[6], out rightDoorsOpen))
                    continue;

                List<TrainUnitType> composition = new List<TrainUnitType>();
                bool validComposition = true;
                for (int i = 0; i < values[7].Length; i++)
                {
                    if (values[7][i] == 'L')
                        composition.Add(TrainUnitType.Locomotive);
                    else if (values[7][i] == 'P')
                        composition.Add(TrainUnitType.Passenger);
                    else if (values[7][i] == 'C')
                        composition.Add(TrainUnitType.Cargo);
                    else
                    {
                        validComposition = false;
                        break;
                    }
                }
                if (!validComposition)
                    continue;

                _masterProgramId = message.Source;
                _activeControllerId = activeControllerId;
                _direction = direction;
                _controlMode = controlMode;
                _leftDoorsOpen = leftDoorsOpen;
                _rightDoorsOpen = rightDoorsOpen;
                _composition.Clear();
                _composition.AddRange(composition);
                _lastMasterStateTime = _elapsedSeconds;
                _hasMasterState = true;
            }
        }

        private float GetCurrentSpeed()
        {
            List<IMyShipController> controllers;
            if (_isFront)
                controllers = _controlMode == 1 ? _frontAutoControllers : _frontManualControllers;
            else
                controllers = _controlMode == 1 ? _rearAutoControllers : _rearManualControllers;

            if (controllers.Count == 0)
            {
                if (_isFront)
                    controllers = _controlMode == 1 ? _frontManualControllers : _frontAutoControllers;
                else
                    controllers = _controlMode == 1 ? _rearManualControllers : _rearAutoControllers;
            }

            return controllers.Count > 0 ? (float)controllers[0].GetShipSpeed() : 0f;
        }

        private void FindTaggedBlocks<T>(List<T> blocks, params string[] tags)
            where T : class, IMyTerminalBlock
        {
            GridTerminalSystem.GetBlocksOfType(blocks, block =>
            {
                if (block.CubeGrid != Me.CubeGrid)
                    return false;

                for (int i = 0; i < tags.Length; i++)
                    if (block.CustomName.IndexOf(tags[i], StringComparison.OrdinalIgnoreCase) < 0)
                        return false;

                return true;
            });
        }

        private static bool HasTag(IMyTerminalBlock block, string tag)
        {
            return block.CustomName.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TryParseFlag(string value, out bool result)
        {
            result = value == "1";
            return result || value == "0";
        }
    }
}
