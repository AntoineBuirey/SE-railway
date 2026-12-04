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
    public class Train
    {
        public long Address { get; } // the address of the train's IGC
        public long Id { get; } // the unique id of the grid, which can be detected by sensors
        public string Name { get; private set; } // the custom name of the train, only used for display purposes

        private readonly IMyIntergridCommunicationSystem ICG;

        private Train(IMyIntergridCommunicationSystem igc, long address, long id, string name)
        {
            Address = address;
            Name = name;
            Id = id;
            ICG = igc;
        }

        public static Train CreateUnregisteredTrain(IMyIntergridCommunicationSystem igc, string name)
        {
            // generate a random id for the train
            long id = new Random().Next();
            return new Train(igc, 0, id, name);
        }

        /**
        * create a Train object from a string in the format "Address,Id,Name"
        */
        public static Train FromString(IMyIntergridCommunicationSystem igc, string message)
        {
            string[] parts = message.Split(',');
            if (parts.Length != 3)
                throw new ArgumentException($"Invalid train message: {message}");
            
            long address;
            if (!long.TryParse(parts[0], out address))
                throw new ArgumentException($"Invalid train address: {parts[0]}");

            long id;
            if (!long.TryParse(parts[1], out id))
                throw new ArgumentException($"Invalid train id: {parts[1]}");

            string name = parts[2];

            return new Train(igc, address, id, name);
        }

        /**
        * convert a Train object to a string in the format "Address,Id,Name"
        */
        public override string ToString()
        {
            return $"{Address},{Id},{Name}";
        }

        /**
        * tag : ICS_SIGNAL_BROADCAST_TRAINS_TAG
        * handle updates from the train, in the format "Address,Id,Name"
        */
        public static void HandleBroadcast(
            IMyIntergridCommunicationSystem igc,
            string message,
            Dictionary<long, Train> trains
        )
        {
            Train train = FromString(igc, message);
            trains[train.Id] = train;
        }

        /**
        * send a ICS_SERVER2TRAIN_INFO_TAG message to the train with the next signal status and speed
        */
        public void SendSignalStatus(Signal signal)
        {
            if (Address == 0)
            {
                // this means that the train is not registered, so we don't send any message
                return;
            }
            string message = $"{(int)signal.GetStatus()},{signal.GetSpeed()}";
            ICG.SendUnicastMessage(Address, TAGS.ICS_SERVER2TRAIN_INFO_TAG, message);
        }

        public void SendSpeedOrder(int speed)
        {
            if (Address == 0)
            {
                // this means that the train is not registered, so we don't send any message
                return;
            }
            string message = $"{(int)Order.SPEED},{speed}";
            ICG.SendUnicastMessage(Address, TAGS.ICS_SERVER2TRAIN_ORDER_TAG, message);
        }

        public void SendStopOrder(bool stop)
        {
            if (Address == 0)
            {
                // this means that the train is not registered, so we don't send any message
                return;
            }
            string message = $"{(int)Order.STOP},{stop}";
            ICG.SendUnicastMessage(Address, TAGS.ICS_SERVER2TRAIN_ORDER_TAG, message);
        }
    }
}
        

        