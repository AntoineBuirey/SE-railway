using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using System;
using System.Collections.Generic;
using System.Text;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        private enum TrainControlMode
        {
            None = 0,
            Auto = 1,
            Manual = 2
        }

        private const string IGCChannel = "TrainMasterV2";
        private const double CouplerMatchDistance = 2.0;
        private const double ShortLightRange = 1.0;
        private const double LongLightRange = 10.0;
        private const double ControllerTimeout = 5.0;
        private const double TopologyReportTimeout = 6.0;
        private const double CompositionStabilityTime = 2.0;
        private const double OrientationStabilityTime = 3.0;

        private readonly List<IMyDoor> _leftDoors = new List<IMyDoor>();
        private readonly List<IMyDoor> _rightDoors = new List<IMyDoor>();
        private readonly List<IMyDoor> _frontDoors = new List<IMyDoor>();
        private readonly List<IMyDoor> _rearDoors = new List<IMyDoor>();
        private readonly List<IMyLightingBlock> _frontLights = new List<IMyLightingBlock>();
        private readonly List<IMyLightingBlock> _rearLights = new List<IMyLightingBlock>();
        private readonly List<string> _queuedDoorCommands = new List<string>();
        private readonly Dictionary<long, NodeReport> _nodesByGrid = new Dictionary<long, NodeReport>();
        private readonly List<TrainUnitType> _trainComposition = new List<TrainUnitType>();
        private readonly List<TrainUnitType> _pendingTrainComposition = new List<TrainUnitType>();
        private readonly StringBuilder _reportBuffer = new StringBuilder();

        public List<TrainUnitType> TrainComposition
        {
            get { return _trainComposition; }
        }

        private IMyTerminalBlock _frontCoupler;
        private IMyTerminalBlock _rearCoupler;
        private IMyBroadcastListener _broadcastListener;
        private Action _loadProgramState = null;
        private Action _saveProgramState = null;
        private Action<StringBuilder> _appendProgramDisplay = null;
        private bool _isLocomotive;
        private TrainUnitType _unitType;
        private bool _fatal;
        private bool _topologyError;
        private bool _orientationAvailable;
        private bool _isReversed;
        private bool _hasStableOrientation;
        private bool _stableOrientationReversed;
        private long _stableOrientationControllerId;
        private double _lastStableOrientationTime;
        private bool _hasControllerHeartbeat;
        private long _activeControllerId;
        private int _activeDirection;
        private TrainControlMode _activeControlMode;
        private long _directionRevision;
        private double _elapsedSeconds;
        private double _lastControllerHeartbeat;
        private double _pendingCompositionSince;
        private double _nextBeaconTime;
        private double _nextDirectionHeartbeat;

        /// <summary>
        /// Reports the current position, coupling state, and identification details of a rail node.
        /// </summary>
        private sealed class NodeReport
        {
            public long ProgramId;
            public long GridId;
            public bool IsLocomotive;
            public TrainUnitType UnitType;
            public bool FrontCoupled;
            public Vector3D FrontPosition;
            public Vector3D FrontVelocity;
            public bool RearCoupled;
            public Vector3D RearPosition;
            public Vector3D RearVelocity;
            public long PositionTimestampTicks;
            public bool HasLeftDoors;
            public bool LeftDoorsOpen;
            public bool HasRightDoors;
            public bool RightDoorsOpen;
            public bool OrientationAvailable;
            public bool IsReversed;
            public double LastSeen;
        }

        /// <summary>
        /// Defines a coupling point on a node.
        /// </summary>
        /// <remarks>Contains the node, coupling orientation, and position.</remarks>
        private sealed class CouplerEndpoint
        {
            public NodeReport Node;
            public bool IsFront;
            public Vector3D Position;
        }

        /// <summary>
        /// Represents an edge between two train grid identifiers.
        /// </summary>
        /// <remarks>Contains the first and second grid identifiers, and a flag indicating if the edge is reversed.</remarks>
        private sealed class TrainEdge
        {
            public long FirstGrid;
            public long SecondGrid;
            public bool FirstIsFront;
            public bool SecondIsFront;
            public bool Reversed;
        }

        /// <summary>
        /// Finds and validates shared blocks, loads locomotive state, and initializes inter-grid communication.
        /// </summary>
        /// <param name="unitType">The type of train unit managed by this script.</param>
        private void InitializeCommon(TrainUnitType unitType)
        {
            _unitType = unitType;
            _isLocomotive = unitType == TrainUnitType.Locomotive;
            FindTaggedBlocks(_leftDoors,    BlockTags.TrainDoor,  BlockTags.Left);
            FindTaggedBlocks(_rightDoors,   BlockTags.TrainDoor,  BlockTags.Right);
            FindTaggedBlocks(_frontDoors,   BlockTags.TrainDoor,  BlockTags.Front);
            FindTaggedBlocks(_rearDoors,    BlockTags.TrainDoor,  BlockTags.Rear);

            FindTaggedBlocks(_frontLights,  BlockTags.TrainLight, BlockTags.Front);
            FindTaggedBlocks(_rearLights,   BlockTags.TrainLight, BlockTags.Rear);

            _frontCoupler = FindTaggedBlock<IMyTerminalBlock>(BlockTags.TrainCoupler, BlockTags.Front);
            _rearCoupler =  FindTaggedBlock<IMyTerminalBlock>(BlockTags.TrainCoupler, BlockTags.Rear);

            ValidateBlockCount("left lateral doors", _leftDoors.Count, 0, -1);
            ValidateBlockCount("right lateral doors", _rightDoors.Count, 0, -1);
            ValidateBlockCount("front doors", _frontDoors.Count, 0, 1);
            ValidateBlockCount("rear doors", _rearDoors.Count, 0, 1);
            if (_fatal)
            {
                StopForConfigurationError();
                return;
            }

            _broadcastListener = IGC.RegisterBroadcastListener(IGCChannel);
            if (_loadProgramState != null)
                _loadProgramState();
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            EndCommonRun();
        }

        /// <summary>
        /// Finds blocks with all given tags in their custom name and adds them to the provided list.
        /// </summary>
        /// <typeparam name="T">The terminal-block interface to search for.</typeparam>
        /// <param name="tag">The list of tags to match in the block name.</param>
        /// <param name="blocks">The list to populate with matching blocks.</param>
        private void FindTaggedBlocks<T>(List<T> blocks, params string[] tags)
            where T : class, IMyTerminalBlock
        {
            GridTerminalSystem.GetBlocksOfType(blocks, 
                block => IsSameGrid(block) && HasAllTags(block, tags));
        }

        private T FindTaggedBlock<T>(params string[] tags)
            where T : class, IMyTerminalBlock
        {
            List<T> canditates = new List<T>();
            FindTaggedBlocks(canditates, tags);
            if (canditates.Count > 0)
            {
               return canditates[0];
            }
            return null;
        }

        /// <summary>
        /// Determines whether the specified block is on the same grid.
        /// </summary>
        /// <param name="block">The block to compare with the current block's grid.</param>
        /// <returns>true if the specified block is on the same grid; otherwise, false.</returns>
        private bool IsSameGrid(IMyTerminalBlock block)
        {
            return block.CubeGrid == Me.CubeGrid;
        }

        /// <summary>
        /// Determines whether a terminal block has all the specified tags.
        /// </summary>
        /// <param name="block">The terminal block to check.</param>
        /// <param name="tags">The list of tags to check for.</param>
        /// <returns>true if the block has all the specified tags; otherwise, false.</returns>
        private bool HasAllTags(IMyTerminalBlock block, params string[] tags)
        {
            foreach (string tag in tags)
            {
                if (!HasTag(block, tag))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Determines whether a terminal block's custom name contains the specified tag.
        /// </summary>
        /// <param name="block">The terminal block whose custom name is examined.</param>
        /// <param name="tag">The tag to search for.</param>
        /// <returns><see langword="true"/> if the custom name contains the tag, ignoring case; otherwise, <see
        /// langword="false"/>.</returns>
        private bool HasTag(IMyTerminalBlock block, string tag)
        {
            return block.CustomName.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Reports a missing or excessive block count and marks the configuration as invalid.
        /// </summary>
        /// <param name="name">The block category used in the diagnostic.</param>
        /// <param name="count">The number of matching blocks found.</param>
        /// <param name="minimum">The minimum accepted number of blocks.</param>
        /// <param name="maximum">The maximum accepted number, or -1 for no upper limit.</param>
        private void ValidateBlockCount(string name, int count, int minimum, int maximum)
        {
            if (count < minimum)
            {
                Report("ERROR: Required " + name + " not found on this grid.");
                _fatal = true;
            }

            if (maximum >= 0 && count > maximum)
            {
                Report("WARNING: Found " + count + " " + name + "; expected at most " + maximum + ".");
                _fatal = true;
            }
        }

        /// <summary>
        /// Disables scheduled execution and displays configuration diagnostics.
        /// </summary>
        private void StopForConfigurationError()
        {
            Runtime.UpdateFrequency = UpdateFrequency.None;
            EndCommonRun();
        }

        /// <summary>
        /// Processes received messages, refreshes train topology, and maintains periodic state broadcasts.
        /// </summary>
        private void BeginCommonRun()
        {
            _reportBuffer.Clear();
            _elapsedSeconds += Runtime.TimeSinceLastRun.TotalSeconds;
            ReceiveMessages();

            if (_elapsedSeconds >= _nextBeaconTime)
            {
                BroadcastBeacon();
                _nextBeaconTime = _elapsedSeconds + 1.0;
            }

            RemoveStaleReports();
            CheckControllerTimeout();
            RefreshTopology();

            for (int i = 0; i < _queuedDoorCommands.Count; i++)
                TryExecuteDoorCommand(_queuedDoorCommands[i], false);
            _queuedDoorCommands.Clear();

            if (_isLocomotive &&
                _activeControllerId == Me.EntityId &&
                _activeDirection != 0 &&
                _elapsedSeconds >= _nextDirectionHeartbeat)
            {
                BroadcastDirectionState();
                _nextDirectionHeartbeat = _elapsedSeconds + 1.0;
                _lastControllerHeartbeat = _elapsedSeconds;
                _hasControllerHeartbeat = true;
            }
        }

        /// <summary>
        /// Writes buffered diagnostics to programmable block output and its built-in screen.
        /// </summary>
        private void EndCommonRun()
        {
            string output = _reportBuffer.ToString();
            if (output.Length > 0)
                Echo(output);

            StringBuilder display = new StringBuilder();
            if (_appendProgramDisplay != null)
                _appendProgramDisplay(display);
            if (output.Length > 0)
            {
                if (display.Length > 0)
                    display.AppendLine();
                display.Append(output);
            }
            if (display.Length > 0 && Me.GetSurface(0).ContentType != ContentType.SCRIPT)
                Me.GetSurface(0).WriteText(display.ToString());

            _reportBuffer.Clear();
        }

        /// <summary>
        /// Adds a message to the output buffer for the current script run.
        /// </summary>
        /// <param name="message">The diagnostic or status message to display.</param>
        private void Report(string message)
        {
            _reportBuffer.AppendLine(message);
        }

        /// <summary>
        /// Drains pending IGC messages and queues remote lateral-door commands for this run.
        /// </summary>
        private void ReceiveMessages()
        {
            _queuedDoorCommands.Clear();
            while (_broadcastListener.HasPendingMessage)
            {
                MyIGCMessage message = _broadcastListener.AcceptMessage();
                if (message.Source == Me.EntityId)
                    continue;

                string payload = message.Data as string;
                if (string.IsNullOrEmpty(payload))
                    continue;

                if (payload.StartsWith("B|", StringComparison.Ordinal))
                    ReceiveBeacon(payload, message.Source);
                else if (payload.StartsWith("D|", StringComparison.Ordinal))
                    ReceiveDirectionState(payload, message.Source);
                else if (payload.StartsWith("C|", StringComparison.Ordinal))
                    _queuedDoorCommands.Add(payload.Substring(2));
            }
        }

        /// <summary>
        /// Updates the cached topology report from a connected programmable block.
        /// </summary>
        /// <param name="payload">The serialized beacon payload.</param>
        /// <param name="sourceId">The entity ID reported by the IGC message.</param>
        private void ReceiveBeacon(string payload, long sourceId)
        {
            string[] values = payload.Split('|');
            long programId;
            long gridId;
            bool isLocomotive;
            bool frontCoupled;
            bool rearCoupled;
            bool hasLeftDoors = false;
            bool leftDoorsOpen = false;
            bool hasRightDoors = false;
            bool rightDoorsOpen = false;
            bool orientationAvailable = false;
            bool isReversed = false;
            int unitTypeValue = 0;
            long positionTimestampTicks = DateTime.UtcNow.Ticks;
            Vector3D frontPosition;
            Vector3D rearPosition;

            if ((values.Length != 8 && values.Length != 14 && values.Length != 15 && values.Length != 16) ||
                !long.TryParse(values[1], out programId) ||
                !long.TryParse(values[2], out gridId) ||
                !TryParseFlag(values[3], out isLocomotive) ||
                !TryParseFlag(values[4], out frontCoupled) ||
                !TryParseVector(values[5], out frontPosition) ||
                !TryParseFlag(values[6], out rearCoupled) ||
                !TryParseVector(values[7], out rearPosition) ||
                ((values.Length == 14 || values.Length == 15 || values.Length == 16) &&
                    (!TryParseFlag(values[8], out hasLeftDoors) ||
                     !TryParseFlag(values[9], out leftDoorsOpen) ||
                     !TryParseFlag(values[10], out hasRightDoors) ||
                     !TryParseFlag(values[11], out rightDoorsOpen) ||
                     !TryParseFlag(values[12], out orientationAvailable) ||
                     !TryParseFlag(values[13], out isReversed))) ||
                ((values.Length == 15 || values.Length == 16) &&
                    (!int.TryParse(values[14], out unitTypeValue) ||
                     unitTypeValue < (int)TrainUnitType.Locomotive ||
                     unitTypeValue > (int)TrainUnitType.Cargo)) ||
                (values.Length == 16 &&
                    (!long.TryParse(values[15], out positionTimestampTicks) ||
                     positionTimestampTicks <= 0)) ||
                programId != sourceId)
                return;

            if (values.Length != 15 && values.Length != 16)
                unitTypeValue = isLocomotive ? (int)TrainUnitType.Locomotive : (int)TrainUnitType.Passenger;
            if (isLocomotive != (unitTypeValue == (int)TrainUnitType.Locomotive))
                return;

            NodeReport node = new NodeReport();
            node.ProgramId = programId;
            node.GridId = gridId;
            node.IsLocomotive = isLocomotive;
            node.UnitType = (TrainUnitType)unitTypeValue;
            node.FrontCoupled = frontCoupled;
            node.FrontPosition = frontPosition;
            node.RearCoupled = rearCoupled;
            node.RearPosition = rearPosition;
            node.HasLeftDoors = hasLeftDoors;
            node.LeftDoorsOpen = leftDoorsOpen;
            node.HasRightDoors = hasRightDoors;
            node.RightDoorsOpen = rightDoorsOpen;
            node.OrientationAvailable = orientationAvailable;
            node.IsReversed = isReversed;
            node.LastSeen = _elapsedSeconds;
            node.PositionTimestampTicks = positionTimestampTicks;

            NodeReport previous;
            if (_nodesByGrid.TryGetValue(gridId, out previous) && previous.ProgramId == programId)
            {
                double sampleInterval = (positionTimestampTicks - previous.PositionTimestampTicks) /
                    (double)TimeSpan.TicksPerSecond;
                if (frontCoupled && previous.FrontCoupled && sampleInterval > 0)
                    node.FrontVelocity = (frontPosition - previous.FrontPosition) / sampleInterval;
                if (rearCoupled && previous.RearCoupled && sampleInterval > 0)
                    node.RearVelocity = (rearPosition - previous.RearPosition) / sampleInterval;
            }

            _nodesByGrid[gridId] = node;
        }

        /// <summary>
        /// Parses and validates a direction-state broadcast from its controlling locomotive.
        /// </summary>
        /// <param name="payload">The serialized direction-state payload.</param>
        /// <param name="sourceId">The entity ID reported by the IGC message.</param>
        private void ReceiveDirectionState(string payload, long sourceId)
        {
            string[] values = payload.Split('|');
            long controllerId;
            int direction;
            int controlMode;
            long revision;
            if (values.Length != 5 ||
                !long.TryParse(values[1], out controllerId) ||
                !int.TryParse(values[2], out direction) ||
                !int.TryParse(values[3], out controlMode) ||
                !long.TryParse(values[4], out revision) ||
                controlMode < (int)TrainControlMode.None ||
                controlMode > (int)TrainControlMode.Manual)
                return;

            ApplyDirectionState(
                controllerId,
                direction,
                (TrainControlMode)controlMode,
                revision,
                sourceId);
        }

        /// <summary>
        /// Applies a newer direction state and refreshes the controller heartbeat when valid.
        /// </summary>
        /// <param name="controllerId">The locomotive programmable block controlling the train.</param>
        /// <param name="direction">The active local direction: 1 for front, -1 for rear, or 0 for unset.</param>
        /// <param name="controlMode">The selected manual or automatic control mode.</param>
        /// <param name="revision">The ordering value assigned when the direction was selected.</param>
        /// <param name="sourceId">The sender entity ID, which must match the controller ID.</param>
        private void ApplyDirectionState(
            long controllerId,
            int direction,
            TrainControlMode controlMode,
            long revision,
            long sourceId)
        {
            if (controllerId <= 0 ||
                sourceId != controllerId ||
                (direction != 1 && direction != -1 && direction != 0) ||
                (direction == 0 && controlMode != TrainControlMode.None) ||
                (direction != 0 && controlMode != TrainControlMode.None &&
                    controlMode != TrainControlMode.Auto &&
                    controlMode != TrainControlMode.Manual))
                return;

            long activeControllerId = direction == 0 ? 0 : controllerId;
            bool sameState = activeControllerId == _activeControllerId &&
                direction == _activeDirection &&
                controlMode == _activeControlMode &&
                revision == _directionRevision;
            if (!sameState)
            {
                bool newer = revision > _directionRevision ||
                    (revision == _directionRevision && controllerId < _activeControllerId);
                if (!newer)
                    return;

                _activeControllerId = activeControllerId;
                _activeDirection = direction;
                _activeControlMode = controlMode;
                _directionRevision = revision;
                if (_saveProgramState != null)
                    _saveProgramState();
                Report(direction == 0
                    ? "Active train direction was unset by locomotive " + controllerId + "."
                    : "Active train direction and control mode received from locomotive " + controllerId + ".");
            }

            if (direction == 0)
            {
                _hasControllerHeartbeat = false;
            }
            else
            {
                _lastControllerHeartbeat = _elapsedSeconds;
                _hasControllerHeartbeat = true;
            }
        }

        /// <summary>
        /// Clears persisted direction state when the active locomotive stops sending heartbeats.
        /// </summary>
        private void CheckControllerTimeout()
        {
            if (_activeControllerId == 0 || _activeDirection == 0)
                return;

            if (_hasControllerHeartbeat &&
                _elapsedSeconds - _lastControllerHeartbeat <= ControllerTimeout)
                return;

            if (!_hasControllerHeartbeat && _elapsedSeconds < ControllerTimeout)
                return;

            _activeControllerId = 0;
            _activeDirection = 0;
            _activeControlMode = TrainControlMode.None;
            _directionRevision = 0;
            _hasControllerHeartbeat = false;
            if (_saveProgramState != null)
                _saveProgramState();
            Report("WARNING: Active locomotive is no longer connected; train direction was reset.");
        }

        /// <summary>
        /// Removes topology reports that have not been refreshed within the timeout.
        /// </summary>
        private void RemoveStaleReports()
        {
            List<long> staleGridIds = new List<long>();
            foreach (KeyValuePair<long, NodeReport> item in _nodesByGrid)
            {
                if (item.Key != Me.CubeGrid.EntityId &&
                    _elapsedSeconds - item.Value.LastSeen > TopologyReportTimeout)
                    staleGridIds.Add(item.Key);
            }

            for (int i = 0; i < staleGridIds.Count; i++)
                _nodesByGrid.Remove(staleGridIds[i]);
        }

        /// <summary>
        /// Publishes this grid's coupler state and world positions to its connected construct.
        /// </summary>
        private void BroadcastBeacon()
        {
            NodeReport local = CreateLocalReport();
            _nodesByGrid[local.GridId] = local;

            string payload = "B|" +
                local.ProgramId.ToString() + "|" +
                local.GridId.ToString() + "|" +
                (local.IsLocomotive ? "1" : "0") + "|" +
                (local.FrontCoupled ? "1" : "0") + "|" +
                FormatVector(local.FrontPosition, local.FrontCoupled) + "|" +
                (local.RearCoupled ? "1" : "0") + "|" +
                FormatVector(local.RearPosition, local.RearCoupled) + "|" +
                (local.HasLeftDoors ? "1" : "0") + "|" +
                (local.LeftDoorsOpen ? "1" : "0") + "|" +
                (local.HasRightDoors ? "1" : "0") + "|" +
                (local.RightDoorsOpen ? "1" : "0") + "|" +
                (local.OrientationAvailable ? "1" : "0") + "|" +
                (local.IsReversed ? "1" : "0") + "|" +
                ((int)local.UnitType).ToString() + "|" +
                local.PositionTimestampTicks.ToString();

            IGC.SendBroadcastMessage(IGCChannel, payload, TransmissionDistance.ConnectedConstructs);
        }

        /// <summary>
        /// Creates the current topology report for this programmable block's physical grid.
        /// </summary>
        /// <returns>The grid identity, locomotive flag, and coupled-end positions.</returns>
        private NodeReport CreateLocalReport()
        {
            NodeReport node = new NodeReport();
            node.ProgramId = Me.EntityId;
            node.GridId = Me.CubeGrid.EntityId;
            node.IsLocomotive = _isLocomotive;
            node.UnitType = _unitType;
            node.FrontCoupled = IsCoupled(_frontCoupler);
            node.FrontPosition = node.FrontCoupled ? _frontCoupler.GetPosition() : Vector3D.Zero;
            node.RearCoupled = IsCoupled(_rearCoupler);
            node.RearPosition = node.RearCoupled ? _rearCoupler.GetPosition() : Vector3D.Zero;
            node.HasLeftDoors = _leftDoors.Count > 0;
            node.LeftDoorsOpen = AreDoorsOpen(_leftDoors);
            node.HasRightDoors = _rightDoors.Count > 0;
            node.RightDoorsOpen = AreDoorsOpen(_rightDoors);
            node.OrientationAvailable = _orientationAvailable && !_topologyError;
            node.IsReversed = _isReversed;
            node.LastSeen = _elapsedSeconds;
            node.PositionTimestampTicks = DateTime.UtcNow.Ticks;
            return node;
        }

        /// <summary>
        /// Reads the modded coupled-state property, treating an absent coupler as uncoupled.
        /// </summary>
        /// <param name="coupler">The coupler block to query, or null when the grid has none.</param>
        /// <returns>True when the coupler exists and is coupled.</returns>
        private static bool IsCoupled(IMyTerminalBlock coupler)
        {
            return coupler != null && coupler.GetValueBool("CouplingDevice_Coupled");
        }

        /// <summary>
        /// Broadcasts the current active locomotive, direction, and control mode to the connected construct.
        /// </summary>
        private void BroadcastDirectionState()
        {
            string payload = "D|" +
                _activeControllerId.ToString() + "|" +
                _activeDirection.ToString() + "|" +
                ((int)_activeControlMode).ToString() + "|" +
                _directionRevision.ToString();
            IGC.SendBroadcastMessage(IGCChannel, payload, TransmissionDistance.ConnectedConstructs);
        }

        /// <summary>
        /// Matches coupled endpoints by proximity and computes each grid's orientation in the train.
        /// </summary>
        private void RefreshTopology()
        {
            List<NodeReport> nodes = new List<NodeReport>(_nodesByGrid.Values);
            NodeReport local = CreateLocalReport();
            bool localFound = false;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].GridId == local.GridId)
                {
                    nodes[i] = local;
                    localFound = true;
                    break;
                }
            }
            if (!localFound)
                nodes.Add(local);

            List<CouplerEndpoint> endpoints = new List<CouplerEndpoint>();
            long currentTimestampTicks = DateTime.UtcNow.Ticks;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].FrontCoupled)
                {
                    CouplerEndpoint endpoint = new CouplerEndpoint();
                    endpoint.Node = nodes[i];
                    endpoint.IsFront = true;
                    double positionAge = Math.Max(0,
                        (currentTimestampTicks - nodes[i].PositionTimestampTicks) /
                        (double)TimeSpan.TicksPerSecond);
                    endpoint.Position = nodes[i].FrontPosition + nodes[i].FrontVelocity * positionAge;
                    endpoints.Add(endpoint);
                }
                if (nodes[i].RearCoupled)
                {
                    CouplerEndpoint endpoint = new CouplerEndpoint();
                    endpoint.Node = nodes[i];
                    endpoint.IsFront = false;
                    double positionAge = Math.Max(0,
                        (currentTimestampTicks - nodes[i].PositionTimestampTicks) /
                        (double)TimeSpan.TicksPerSecond);
                    endpoint.Position = nodes[i].RearPosition + nodes[i].RearVelocity * positionAge;
                    endpoints.Add(endpoint);
                }
            }

            List<TrainEdge> edges = new List<TrainEdge>();
            int[] nearest = new int[endpoints.Count];
            bool[] tied = new bool[endpoints.Count];
            double[] nearestDistance = new double[endpoints.Count];
            for (int i = 0; i < nearest.Length; i++)
            {
                nearest[i] = -1;
                nearestDistance[i] = double.MaxValue;
            }

            for (int i = 0; i < endpoints.Count; i++)
            {
                for (int j = i + 1; j < endpoints.Count; j++)
                {
                    if (endpoints[i].Node.GridId == endpoints[j].Node.GridId)
                        continue;

                    double distance = Vector3D.Distance(endpoints[i].Position, endpoints[j].Position);
                    if (distance > CouplerMatchDistance)
                        continue;

                    UpdateNearest(i, j, distance, nearest, nearestDistance, tied);
                    UpdateNearest(j, i, distance, nearest, nearestDistance, tied);
                }
            }

            bool invalidTopology = false;
            string topologyMessage = "ERROR: Coupler pairing is ambiguous within 2 metres.";
            for (int i = 0; i < endpoints.Count; i++)
            {
                if (tied[i])
                    invalidTopology = true;

                int partner = nearest[i];
                if (partner < 0 && _elapsedSeconds >= TopologyReportTimeout)
                {
                    invalidTopology = true;
                    topologyMessage = "ERROR: A coupled coupler has no matching coupler within 2 metres.";
                }
                if (partner < 0 || i > partner)
                    continue;

                if (nearest[partner] != i || tied[partner])
                {
                    invalidTopology = true;
                    continue;
                }

                TrainEdge edge = new TrainEdge();
                edge.FirstGrid = endpoints[i].Node.GridId;
                edge.SecondGrid = endpoints[partner].Node.GridId;
                edge.FirstIsFront = endpoints[i].IsFront;
                edge.SecondIsFront = endpoints[partner].IsFront;
                edge.Reversed = endpoints[i].IsFront == endpoints[partner].IsFront;
                edges.Add(edge);
            }

            Dictionary<long, bool> allOrientations = new Dictionary<long, bool>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (allOrientations.ContainsKey(nodes[i].GridId))
                    continue;
                if (!TraverseTopology(nodes[i].GridId, edges, allOrientations))
                {
                    invalidTopology = true;
                    topologyMessage = "ERROR: Coupler orientation conflict detected in the connected train.";
                }
            }

            long rootGridId = 0;
            if (_activeControllerId != 0)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (nodes[i].ProgramId == _activeControllerId)
                    {
                        rootGridId = nodes[i].GridId;
                        break;
                    }
                }
            }
            else
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!nodes[i].IsLocomotive)
                        continue;
                    if (rootGridId == 0 || nodes[i].GridId < rootGridId)
                        rootGridId = nodes[i].GridId;
                }
            }

            Dictionary<long, bool> rootOrientations = new Dictionary<long, bool>();
            bool rootValid = rootGridId != 0 &&
                TraverseTopology(rootGridId, edges, rootOrientations);
            bool reversed = false;
            bool currentOrientationAvailable = rootValid &&
                rootOrientations.TryGetValue(Me.CubeGrid.EntityId, out reversed);
            if (currentOrientationAvailable)
            {
                _orientationAvailable = true;
                _isReversed = reversed;
                _hasStableOrientation = true;
                _stableOrientationReversed = reversed;
                _stableOrientationControllerId = _activeControllerId;
                _lastStableOrientationTime = _elapsedSeconds;
            }
            else if (_hasStableOrientation &&
                _stableOrientationControllerId == _activeControllerId &&
                _elapsedSeconds - _lastStableOrientationTime <= OrientationStabilityTime)
            {
                _orientationAvailable = true;
                _isReversed = _stableOrientationReversed;
            }
            else
            {
                _orientationAvailable = false;
                _isReversed = false;
                _hasStableOrientation = false;
            }

            if (invalidTopology && !_topologyError)
                Report(topologyMessage);
            else if (!invalidTopology && _topologyError)
                Report("Train coupler topology is consistent again.");
            _topologyError = invalidTopology;
            UpdateTrainComposition(nodes, edges);
        }

        private void UpdateTrainComposition(List<NodeReport> nodes, List<TrainEdge> edges)
        {
            if (!_isLocomotive)
                return;

            Dictionary<long, NodeReport> nodesByGrid = new Dictionary<long, NodeReport>();
            for (int i = 0; i < nodes.Count; i++)
                nodesByGrid[nodes[i].GridId] = nodes[i];

            long localGridId = Me.CubeGrid.EntityId;
            HashSet<long> reachable = new HashSet<long>();
            Queue<long> pending = new Queue<long>();
            reachable.Add(localGridId);
            pending.Enqueue(localGridId);
            while (pending.Count > 0)
            {
                long currentGridId = pending.Dequeue();
                for (int i = 0; i < edges.Count; i++)
                {
                    long neighborGridId = 0;
                    if (edges[i].FirstGrid == currentGridId)
                        neighborGridId = edges[i].SecondGrid;
                    else if (edges[i].SecondGrid == currentGridId)
                        neighborGridId = edges[i].FirstGrid;

                    if (neighborGridId != 0 && reachable.Add(neighborGridId))
                        pending.Enqueue(neighborGridId);
                }
            }

            long startGridId = localGridId;
            int startConnectionCount = CountConnections(startGridId, edges);
            List<long> reachableGridIds = new List<long>(reachable);
            reachableGridIds.Sort();
            for (int i = 0; i < reachableGridIds.Count; i++)
            {
                int connectionCount = CountConnections(reachableGridIds[i], edges);
                if (connectionCount <= 1 &&
                    (startConnectionCount > 1 || reachableGridIds[i] < startGridId))
                {
                    startGridId = reachableGridIds[i];
                    startConnectionCount = connectionCount;
                }
            }

            bool startAtFront = false;
            if (startConnectionCount == 1)
                TryFindConnectedEndpoint(startGridId, edges, out startAtFront);
            else if (startConnectionCount > 1)
                startAtFront = true;

            List<TrainUnitType> orderedComposition = new List<TrainUnitType>();
            HashSet<long> visited = new HashSet<long>();
            long currentGrid = startGridId;
            bool hasPreviousGrid = false;
            bool connectedAtFront = false;
            while (visited.Add(currentGrid))
            {
                NodeReport node;
                if (nodesByGrid.TryGetValue(currentGrid, out node))
                    orderedComposition.Add(node.UnitType);

                bool nextAtFront = hasPreviousGrid ? !connectedAtFront : startAtFront;
                long nextGrid;
                bool nextConnectedAtFront;
                if (!TryFindNeighbor(currentGrid, nextAtFront, edges, out nextGrid, out nextConnectedAtFront) ||
                    visited.Contains(nextGrid))
                    break;

                currentGrid = nextGrid;
                connectedAtFront = nextConnectedAtFront;
                hasPreviousGrid = true;
            }

            for (int i = 0; i < reachableGridIds.Count; i++)
            {
                long gridId = reachableGridIds[i];
                NodeReport node;
                if (visited.Add(gridId) && nodesByGrid.TryGetValue(gridId, out node))
                    orderedComposition.Add(node.UnitType);
            }

            if (AreCompositionsEqual(orderedComposition, _trainComposition))
            {
                _pendingTrainComposition.Clear();
                return;
            }

            if (!AreCompositionsEqual(orderedComposition, _pendingTrainComposition))
            {
                _pendingTrainComposition.Clear();
                _pendingTrainComposition.AddRange(orderedComposition);
                _pendingCompositionSince = _elapsedSeconds;
                return;
            }

            if (_elapsedSeconds - _pendingCompositionSince < CompositionStabilityTime)
                return;

            _trainComposition.Clear();
            _trainComposition.AddRange(_pendingTrainComposition);
            _pendingTrainComposition.Clear();
        }

        private static bool AreCompositionsEqual(
            List<TrainUnitType> first,
            List<TrainUnitType> second)
        {
            if (first.Count != second.Count)
                return false;

            for (int i = 0; i < first.Count; i++)
                if (first[i] != second[i])
                    return false;

            return true;
        }

        private static int CountConnections(long gridId, List<TrainEdge> edges)
        {
            int count = 0;
            for (int i = 0; i < edges.Count; i++)
                if (edges[i].FirstGrid == gridId || edges[i].SecondGrid == gridId)
                    count++;
            return count;
        }

        private static bool TryFindConnectedEndpoint(
            long gridId,
            List<TrainEdge> edges,
            out bool isFront)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].FirstGrid == gridId)
                {
                    isFront = edges[i].FirstIsFront;
                    return true;
                }
                if (edges[i].SecondGrid == gridId)
                {
                    isFront = edges[i].SecondIsFront;
                    return true;
                }
            }

            isFront = false;
            return false;
        }

        private static bool TryFindNeighbor(
            long gridId,
            bool isFront,
            List<TrainEdge> edges,
            out long neighborGridId,
            out bool neighborIsFront)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].FirstGrid == gridId && edges[i].FirstIsFront == isFront)
                {
                    neighborGridId = edges[i].SecondGrid;
                    neighborIsFront = edges[i].SecondIsFront;
                    return true;
                }
                if (edges[i].SecondGrid == gridId && edges[i].SecondIsFront == isFront)
                {
                    neighborGridId = edges[i].FirstGrid;
                    neighborIsFront = edges[i].FirstIsFront;
                    return true;
                }
            }

            neighborGridId = 0;
            neighborIsFront = false;
            return false;
        }

        /// <summary>
        /// Updates an endpoint's closest candidate and records ties within the matching tolerance.
        /// </summary>
        /// <param name="endpoint">The endpoint whose nearest candidate is being updated.</param>
        /// <param name="candidate">The candidate endpoint index.</param>
        /// <param name="distance">The distance between the endpoint positions, in metres.</param>
        /// <param name="nearest">The closest candidate index for each endpoint.</param>
        /// <param name="nearestDistance">The closest candidate distance for each endpoint.</param>
        /// <param name="tied">Whether multiple candidates are equally close within tolerance.</param>
        private static void UpdateNearest(
            int endpoint,
            int candidate,
            double distance,
            int[] nearest,
            double[] nearestDistance,
            bool[] tied)
        {
            if (distance < nearestDistance[endpoint] - 0.01)
            {
                nearest[endpoint] = candidate;
                nearestDistance[endpoint] = distance;
                tied[endpoint] = false;
            }
            else if (Math.Abs(distance - nearestDistance[endpoint]) <= 0.01)
            {
                tied[endpoint] = true;
            }
        }

        /// <summary>
        /// Propagates orientation parity through train links and detects contradictory cycles.
        /// </summary>
        /// <param name="rootGridId">The grid assigned the non-reversed orientation.</param>
        /// <param name="edges">The matched coupler links between grids.</param>
        /// <param name="orientations">Receives the computed reversed state for reachable grids.</param>
        /// <returns>True when all traversed links agree on each grid's orientation.</returns>
        private static bool TraverseTopology(
            long rootGridId,
            List<TrainEdge> edges,
            Dictionary<long, bool> orientations)
        {
            Queue<long> pending = new Queue<long>();
            if (!orientations.ContainsKey(rootGridId))
            {
                orientations[rootGridId] = false;
                pending.Enqueue(rootGridId);
            }

            bool consistent = true;
            while (pending.Count > 0)
            {
                long current = pending.Dequeue();
                bool currentReversed = orientations[current];
                for (int i = 0; i < edges.Count; i++)
                {
                    TrainEdge edge = edges[i];
                    long neighbor;
                    if (edge.FirstGrid == current)
                        neighbor = edge.SecondGrid;
                    else if (edge.SecondGrid == current)
                        neighbor = edge.FirstGrid;
                    else
                        continue;

                    bool expectedReversed = currentReversed ^ edge.Reversed;
                    bool existingReversed;
                    if (orientations.TryGetValue(neighbor, out existingReversed))
                    {
                        if (existingReversed != expectedReversed)
                            consistent = false;
                        continue;
                    }

                    orientations[neighbor] = expectedReversed;
                    pending.Enqueue(neighbor);
                }
            }

            return consistent;
        }

        /// <summary>
        /// Updates the local coupler doors and lights to reflect the current topology and active direction.
        /// </summary>
        private void UpdateCommonOutputs()
        {
            UpdateCouplerDoor(_frontCoupler, _frontDoors);
            UpdateCouplerDoor(_rearCoupler, _rearDoors);
            DisableDoors(_leftDoors);
            DisableDoors(_rightDoors);

            bool activeController = _isLocomotive &&
                _activeControllerId == Me.EntityId &&
                _activeDirection != 0;
            bool directionAvailable = activeController || _orientationAvailable;
            bool frontActive = directionAvailable &&
                _activeDirection != 0 &&
                ((_activeDirection == 1) ^ (!activeController && _isReversed));
            UpdateLights(_frontLights, _frontCoupler, frontActive);
            UpdateLights(_rearLights, _rearCoupler, directionAvailable &&
                _activeDirection != 0 &&
                !frontActive);
        }

        /// <summary>
        /// Opens an uncoupled end door or closes and disables it while its coupler is connected.
        /// </summary>
        /// <param name="coupler">The coupler associated with the doors.</param>
        /// <param name="doors">The end doors controlled by that coupler.</param>
        private static void UpdateCouplerDoor(IMyTerminalBlock coupler, List<IMyDoor> doors)
        {
            if (coupler == null)
                return;

            bool coupled = IsCoupled(coupler);
            for (int i = 0; i < doors.Count; i++)
            {
                IMyDoor door = doors[i];
                // open and disable if coupled, otherwise close and disable
                if (coupled)
                {
                    if (door.Status != DoorStatus.Open && door.Status != DoorStatus.Opening)
                    {
                        door.Enabled = true;
                        door.OpenDoor();
                    }
                    else if (door.Status == DoorStatus.Open)
                    {
                        door.Enabled = false;
                    }
                }
                else
                {
                    if (door.Status != DoorStatus.Closed && door.Status != DoorStatus.Closing)
                    {
                        door.Enabled = true;
                        door.CloseDoor();
                    }
                    else if (door.Status == DoorStatus.Closed)
                    {
                        door.Enabled = false;
                    }
                }
            }
        }

        /// <summary>
        /// Sets local lights to their coupled state and selects active or warning appearance.
        /// </summary>
        /// <param name="lights">The lights associated with one train end.</param>
        /// <param name="coupler">The coupler associated with that end, if present.</param>
        /// <param name="activeDirection">Whether this end is the active direction.</param>
        private static void UpdateLights(
            List<IMyLightingBlock> lights,
            IMyTerminalBlock coupler,
            bool activeDirection)
        {
            bool coupled = IsCoupled(coupler);
            for (int i = 0; i < lights.Count; i++)
            {
                lights[i].Enabled = !coupled;
                lights[i].Color = activeDirection ? Color.White : Color.Red;
                lights[i].Radius = activeDirection ? (float)LongLightRange : (float)ShortLightRange;
            }
        }

        /// <summary>
        /// Executes a recognized lateral-door command and optionally broadcasts it to the train.
        /// </summary>
        /// <param name="argument">The command containing an action and a side.</param>
        /// <param name="broadcast">Whether to send the command to the connected construct.</param>
        /// <returns>True when the argument is a supported door command.</returns>
        private bool TryExecuteDoorCommand(string argument, bool broadcast)
        {
            if (string.IsNullOrWhiteSpace(argument))
                return false;

            string[] parts = argument.Trim().ToLowerInvariant().Split(
                new[] { ' ' },
                StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
                return false;

            bool open = parts[0] == "open";
            bool close = parts[0] == "close";
            bool toggle = parts[0] == "toggle";
            if (!open && !close && !toggle)
                return false;

            List<IMyDoor> firstDoorGroup;
            List<IMyDoor> secondDoorGroup = null;
            if (parts[1] == "all")
            {
                firstDoorGroup = _leftDoors;
                secondDoorGroup = _rightDoors;
            }
            else if (parts[1] == "left")
            {
                firstDoorGroup = IsReversedRelativeToActiveDirection() ? _rightDoors : _leftDoors;
            }
            else if (parts[1] == "right")
            {
                firstDoorGroup = IsReversedRelativeToActiveDirection() ? _leftDoors : _rightDoors;
            }
            else
            {
                return false;
            }

            if (toggle)
            {
                NodeReport local = CreateLocalReport();
                _nodesByGrid[local.GridId] = local;
                open = !AreTrainDoorGroupsOpen(parts[1]);
                close = !open;
                toggle = false;
            }

            ExecuteDoorCommand(firstDoorGroup, open);
            if (secondDoorGroup != null)
                ExecuteDoorCommand(secondDoorGroup, open);

            if (broadcast)
                IGC.SendBroadcastMessage(
                    IGCChannel,
                    "C|" + (open ? "open" : "close") + " " + parts[1],
                    TransmissionDistance.ConnectedConstructs);
            Report("Executed door command: " + (open ? "open" : "close") + " " + parts[1] + ".");
            return true;
        }

        /// <summary>
        /// Checks the reported door state across the train for a requested side or all doors.
        /// </summary>
        /// <param name="side">The train-relative side, or all.</param>
        /// <returns>True when at least one matching door group exists and every such group is open.</returns>
        private bool AreTrainDoorGroupsOpen(string side)
        {
            bool hasDoors = false;
            foreach (KeyValuePair<long, NodeReport> item in _nodesByGrid)
            {
                NodeReport node = item.Value;
                if (side == "all")
                {
                    if (node.HasLeftDoors)
                    {
                        hasDoors = true;
                        if (!node.LeftDoorsOpen)
                            return false;
                    }
                    if (node.HasRightDoors)
                    {
                        hasDoors = true;
                        if (!node.RightDoorsOpen)
                            return false;
                    }
                    continue;
                }

                bool directionIsRear = _activeDirection == -1 && _activeControllerId != 0;
                bool reversed = node.OrientationAvailable && (node.IsReversed ^ directionIsRear);
                bool useRightDoors = (side == "left") == reversed;
                bool hasSideDoors = useRightDoors ? node.HasRightDoors : node.HasLeftDoors;
                if (!hasSideDoors)
                    continue;

                hasDoors = true;
                bool sideDoorsOpen = useRightDoors ? node.RightDoorsOpen : node.LeftDoorsOpen;
                if (!sideDoorsOpen)
                    return false;
            }

            return hasDoors;
        }

        /// <summary>
        /// Checks whether every door in a group is open or opening.
        /// </summary>
        /// <param name="doors">The doors whose collective state is checked.</param>
        /// <returns>True when the group is non-empty and all its doors are open or opening.</returns>
        private static bool AreDoorsOpen(List<IMyDoor> doors)
        {
            if (doors.Count == 0)
                return false;

            for (int i = 0; i < doors.Count; i++)
                if (doors[i].Status != DoorStatus.Open && doors[i].Status != DoorStatus.Opening)
                    return false;

            return true;
        }

        /// <summary>
        /// Determines whether lateral sides must be swapped for this grid's active train direction.
        /// </summary>
        /// <returns>True when train-left and train-right are reversed on this grid.</returns>
        private bool IsReversedRelativeToActiveDirection()
        {
            if (!_orientationAvailable || _topologyError)
                return false;

            bool directionIsRear = _activeDirection == -1 && _activeControllerId != 0;
            return _isReversed ^ directionIsRear;
        }

        /// <summary>
        /// Opens or closes every door in the selected lateral group.
        /// </summary>
        /// <param name="doors">The local doors to operate.</param>
        /// <param name="open">Whether to open the doors; otherwise, close them.</param>
        private static void ExecuteDoorCommand(List<IMyDoor> doors, bool open)
        {
            for (int i = 0; i < doors.Count; i++)
            {
                IMyDoor door = doors[i];
                door.Enabled = true;
                if (open)
                    door.OpenDoor();
                else
                    door.CloseDoor();
            }
        }

        private static void DisableDoors(List<IMyDoor> doors)
        {
            for (int i = 0; i < doors.Count; i++)
                if (doors[i].Status == DoorStatus.Closed || doors[i].Status == DoorStatus.Open)
                    doors[i].Enabled = false;
        }

        /// <summary>
        /// Parses a serialized Boolean flag encoded as 1 or 0.
        /// </summary>
        /// <param name="value">The serialized flag.</param>
        /// <param name="result">Receives the parsed Boolean value.</param>
        /// <returns>True when the input is exactly 1 or 0.</returns>
        private static bool TryParseFlag(string value, out bool result)
        {
            result = value == "1";
            return result || value == "0";
        }

        /// <summary>
        /// Parses a position encoded as integer centimetre coordinates.
        /// </summary>
        /// <param name="value">The serialized coordinates, or a dash for an absent position.</param>
        /// <param name="result">Receives the parsed world position.</param>
        /// <returns>True when the input contains a valid position or the absent-position marker.</returns>
        private static bool TryParseVector(string value, out Vector3D result)
        {
            result = Vector3D.Zero;
            if (value == "-")
                return true;

            string[] coordinates = value.Split(',');
            long encodedX;
            long encodedY;
            long encodedZ;
            if (coordinates.Length != 3 ||
                !long.TryParse(coordinates[0], out encodedX) ||
                !long.TryParse(coordinates[1], out encodedY) ||
                !long.TryParse(coordinates[2], out encodedZ))
                return false;

            double x = encodedX / 100.0;
            double y = encodedY / 100.0;
            double z = encodedZ / 100.0;
            result = new Vector3D(x, y, z);
            return true;
        }

        /// <summary>
        /// Serializes a world position as integer centimetre coordinates.
        /// </summary>
        /// <param name="value">The world position to serialize.</param>
        /// <param name="include">Whether the position is present.</param>
        /// <returns>The coordinate payload, or a dash when the position is absent.</returns>
        private static string FormatVector(Vector3D value, bool include)
        {
            if (!include)
                return "-";

            return ((long)Math.Round(value.X * 100.0)).ToString() + "," +
                ((long)Math.Round(value.Y * 100.0)).ToString() + "," +
                ((long)Math.Round(value.Z * 100.0)).ToString();
        }
    }
}
