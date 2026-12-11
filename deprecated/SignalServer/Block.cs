#pragma warning disable IDE0290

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
    public class Block
    {
        public string Id { get; }
        public int Speed { get; private set; }
        private readonly Dictionary<long, Train> Trains = new Dictionary<long, Train>();
        private readonly List<Signal> Entrances = new List<Signal>();
        private readonly List<Signal> Exits = new List<Signal>();
        private long ActiveExitId;

        public Block(string id, int speed)
        {
            Id = id;
            Speed = speed;
            ActiveExitId = 0;
        }

        /**
        * create a Block object from a string in the format "Id,speed,*TrainsIds"
        */
        public static Block FromString(string str, Dictionary<long, Train> allTrains)
        {
            string[] parts = str.Split(',');
            if (parts.Length < 2)
                throw new ArgumentException($"Invalid block message: {str}");

            string id = parts[0];
            int speed;
            if (!int.TryParse(parts[1], out speed))
                throw new ArgumentException($"Invalid block speed: {parts[1]}");
            
            Block block = new Block(id, speed);

            for (int i = 2; i < parts.Length; i++)
            {
                long trainId;
                if (!long.TryParse(parts[i], out trainId))
                    throw new ArgumentException($"Invalid train id: {parts[i]}");
                
                if (allTrains.ContainsKey(trainId))
                {
                    block.AddTrain(allTrains[trainId]);
                }
            }
            return block;
        }

        /**
        * convert a Block object to a string in the format "Id,speed,*TrainsIds"
        */
        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Id);
            sb.Append(',');
            sb.Append(Speed);
            foreach (var train in Trains.Values)
            {
                sb.Append(',');
                sb.Append(train.Id);
            }
            return sb.ToString();
        }

        public void AddTrain(Train train)
        {
            Trains[train.Id] = train;
            CalculateAndSendSignalStatuses();
        }

        public void RemoveTrain(Train train)
        {
            Trains.Remove(train.Id);
            CalculateAndSendSignalStatuses();
        }

        public void AddEntrance(Signal signal)
        {
            Entrances.Add(signal);
        }

        public void AddExit(Signal signal)
        {
            Exits.Add(signal);
        }

        public Signal GetActiveExit()
        {
            foreach (var exit in Exits)
            {
                if (exit.Address == ActiveExitId)
                    return exit;
            }
            return null;
        }

        public void SetActiveExit(long exitId)
        {
            ActiveExitId = exitId;
        }

        public void SetSpeed(int speed)
        {
            Speed = speed;
        }

        private Block GetNextBlock()
        {
            var activeExit = GetActiveExit();
            if (activeExit != null)
            {
                return activeExit.NextBlock;
            }
            return null;
        }

        public List<Signal> GetEntrances()
        {
            return Entrances;
        }

        public List<Signal> GetExits()
        {
            return Exits;
        }

        public void Update()
        {
            CalculateAndSendSignalStatuses();
        }

        /**
        * calculate the status of the signals based on the number of trains in the block and the next block
        */
        private void CalculateAndSendSignalStatuses()
        {
            foreach (var entrance in Entrances)
            {
                Status status;
                if (Trains.Count > 0)
                {
                    status = Status.CLOSED;
                }
                else
                {
                    var nextBlock = GetNextBlock();
                    if (nextBlock != null && nextBlock.Trains.Count > 0)
                    {
                        status = Status.WARNING;
                    }
                    else
                    {
                        status = Status.OPENED;
                    }
                }
                entrance.SetStatus(status);
            }
        }
    }
}