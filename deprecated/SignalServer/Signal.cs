#pragma warning disable IDE0290

using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data;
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
    public class Signal
    {
        public long Address { get; }
        public Block PreviousBlock { get; private set; }
        public Block NextBlock { get; private set; }
        public Train WaitingTrain { get; private set; } // the train that is currently waiting at the signal, if any

        private Status SignalStatus;
        public int LastContact { get; private set; } = 0;
        
        private readonly IMyIntergridCommunicationSystem IGC;
        
        public Signal(IMyIntergridCommunicationSystem igc, long address, Block previousBlock, Block nextBlock)
        {
            Address = address;
            PreviousBlock = previousBlock;
            NextBlock = nextBlock;
            IGC = igc;
        }

        /**
        * create a Signal object from a string in the format "address,previousBlockId,nextBlockId"
        */
        public static Signal FromString(IMyIntergridCommunicationSystem igc, string message, Dictionary<string, Block> blocks, CustomDataStorage config)
        {
            string[] parts = message.Split(',');
            if (parts.Length != 3)
                throw new ArgumentException($"Invalid signal message: {message}");

            long address;
            if (!long.TryParse(parts[0], out address))
                throw new ArgumentException($"Invalid signal address: {parts[0]}");
            string previousBlockId = parts[1];
            string nextBlockId = parts[2];

            // create blocks if they don't exist
            if (!blocks.ContainsKey(previousBlockId))
            {
                int speed = config.Get(previousBlockId, config.Get(ConfigKeys.DEFAULT_BLOCK_SPEED, Constants.MAX_TRAIN_SPEED));
                blocks[previousBlockId] = new Block(previousBlockId, speed);
            }
            else
            {
                // update the speed of the block if it exists
                int speed;
                if (config.TryGetValue(previousBlockId, out speed))
                {
                    blocks[previousBlockId].SetSpeed(speed);
                }
            }

            if (!blocks.ContainsKey(nextBlockId))
            {
                int speed = config.Get(nextBlockId, config.Get(ConfigKeys.DEFAULT_BLOCK_SPEED, Constants.MAX_TRAIN_SPEED));
                blocks[nextBlockId] = new Block(nextBlockId, speed);
            }
            else
            {
                // update the speed of the block if it exists
                int speed;
                if (config.TryGetValue(nextBlockId, out speed))
                {
                    blocks[nextBlockId].SetSpeed(speed);
                }
            }

            Signal newSignal = new Signal(igc, address, blocks[previousBlockId], blocks[nextBlockId]);

            // add the signal to the blocks
            blocks[previousBlockId].AddExit(newSignal);
            blocks[nextBlockId].AddEntrance(newSignal);

            blocks[previousBlockId].Update();
            blocks[nextBlockId].Update();

            newSignal.UpdateSignal();

            return newSignal;
        }

        /**
        * create a string in the format "address,previousBlockId,nextBlockId" from a Signal object
        */
        public override string ToString()
        {
            return $"{Address},{PreviousBlock.Id},{NextBlock.Id}";
        }

        /**
        * tag : SER_SIGNAL_TO_SERVER
        * handle updates from the signal, in the format "TrainName"
        */
        public void HandleUpdate(string message, Dictionary<long, Train> trains)
        {
            string[] parts = message.Split(',');
            if (parts.Length != 2)
                throw new ArgumentException($"Invalid signal update message: {message}");

            string trainName = parts[0];
            TrainDirection direction;
            if (!Enum.TryParse(parts[1], out direction))
            {
                throw new ArgumentException($"Invalid train direction: {parts[1]}");
            }

            // find the train by name
            Train train = trains.Values.FirstOrDefault(t => t.Name == trainName);
            if (train == null)
            {
                // this means that the train is not registered
                train = Train.CreateUnregisteredTrain(IGC, trainName);
                trains[train.Id] = train;
            }

            if (direction == TrainDirection.FORWARD)
            {
                // send order to the train according to the status of the signal
                if (SignalStatus == Status.CLOSED)
                {
                    train.SendStopOrder(true);
                    WaitingTrain = train;
                }
                else if (SignalStatus == Status.OPENED || SignalStatus == Status.WARNING || SignalStatus == Status.ERROR)
                {
                    int speed = GetSpeed();
                    train.SendSpeedOrder(speed);
                }
                
                PreviousBlock.RemoveTrain(train);
                NextBlock.AddTrain(train);
            }
            else if (direction == TrainDirection.BACKWARD)
            {
                // if the train is going backward, it means it is leaving the next block and entering the previous block
                NextBlock.RemoveTrain(train);
                PreviousBlock.AddTrain(train);
            }

            // send the next signal status and speed to the train
            Signal nextSignal = NextBlock.GetActiveExit();
            train.SendSignalStatus(nextSignal);
        }

        /**
        * tag : ICS_SIGNAL_BROADCAST_BLOCKS_TAG
        * handle updates from the signal, in the format "Address,PreviousBlockId,NextBlockId"
        */
        public static void HandleBroadcast(
            IMyIntergridCommunicationSystem igc,
            string message,
            Dictionary<string, Block> blocks,
            CustomDataStorage config,
            Dictionary<long, Signal> signals
        ) {
            
            Signal signal = FromString(igc, message, blocks, config);
            signals[signal.Address] = signal;
            signal.UpdateSignal();
        }

        /**
        * calculate the speed the signal should display, based on the original speed of the following block, and the status of the signal
        */
        public int GetSpeed()
        {
            switch (SignalStatus)
            {
                case Status.CLOSED:
                    return 0;
                case Status.OPENED:
                    return Math.Min(Constants.MAX_TRAIN_SPEED, NextBlock.Speed);
                case Status.WARNING:
                    return Math.Min(
                        Constants.MAX_TRAIN_SPEED_WARNING,
                        Math.Max(
                            Constants.MIN_TRAIN_SPEED_WARNING,
                            NextBlock.Speed/2
                            )
                        );
                case Status.ERROR:
                    return Math.Min(Constants.MAX_TRAIN_SPEED_ERROR, NextBlock.Speed);
                default:
                    throw new InvalidOperationException();
            }
        }

        /**
        * set the status of the signal, and send a message to the signal with the new status and speed
        * also send a speed order to the waiting train if there is one, and the signal is not closed anymore
        */
        public void SetStatus(Status status)
        {
            SignalStatus = status;
            UpdateSignal();
        }

        private void UpdateSignal()
        {
            int speed = GetSpeed();
            bool received = IGC.SendUnicastMessage(Address, TAGS.ICS_SERVER2SIGNAL_TAG, $"{SignalStatus},{speed}");
            if (received)
            {
                LastContact = 0;
            }
            else
            {
                // if the signal is not responding, set the status to ERROR
                SignalStatus = Status.ERROR;
            }
            UpdateWaitingTrain();
        }

        private void UpdateWaitingTrain()
        {
            if (WaitingTrain != null)
            {
                if (SignalStatus == Status.OPENED || SignalStatus == Status.WARNING || SignalStatus == Status.ERROR)
                {
                    int speed = GetSpeed();
                    WaitingTrain.SendSpeedOrder(speed); // give the train the speed allowed by the signal
                    WaitingTrain.SendStopOrder(false); // allow for the train to move again
                    WaitingTrain = null;
                }
            }
        }

        public Status GetStatus()
        {
            return SignalStatus;
        }

        public void Update()
        {
            LastContact++;
        }
    }
}