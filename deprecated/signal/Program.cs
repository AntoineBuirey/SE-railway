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
        private readonly CustomDataStorage Config;
        private readonly IMyTextSurface Lcd;

        private readonly IMyLightingBlock Light;
        private readonly IMySensorBlock Sensor1;
        private readonly IMySensorBlock Sensor2;
        private readonly IMyTextSurface SpeedLcd;

        private Status SignalStatus;
        private string SignalErrorReason;
        private int SignalSpeed;
        private int BroadcastTimer;

        private string TrainOnSignalName; // the name of the train that is currently waiting at the signal, if any (null if no train is waiting)
        private TrainDirection LastTrainDirection; // the direction of the last train detected by the signal

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update100;
            Config = new CustomDataStorage(Me); // read config from CustomData

            Lcd = Me.GetSurface(0);
            Lcd.ContentType = ContentType.TEXT_AND_IMAGE;

            SignalStatus = Status.ERROR; // error unless tell otherwise by the server
            SignalErrorReason = "Waiting for the server to provide the signal status.";
            SignalSpeed = 0; // speed is 0 unless tell otherwise by the server

            Light = GridTerminalSystem.GetBlockWithName(Config.Get(ConfigKeys.LIGHT_NAME, "")) as IMyLightingBlock;
            Sensor1 = GridTerminalSystem.GetBlockWithName(Config.Get(ConfigKeys.SENSOR_1_NAME, "")) as IMySensorBlock;
            Sensor2 = GridTerminalSystem.GetBlockWithName(Config.Get(ConfigKeys.SENSOR_2_NAME, "")) as IMySensorBlock;

            SpeedLcd = GridTerminalSystem.GetBlockWithName(Config.Get(ConfigKeys.SPEED_LCD_NAME, "")) as IMyTextSurface;

            if (Sensor1 == null)
            {
                SignalErrorReason = $"Sensor 1 not found: {Config.Get(ConfigKeys.SENSOR_1_NAME, "")}";
                Echo(SignalErrorReason);
                return;
            }
            if (Sensor2 == null)
            {
                SignalErrorReason = $"Sensor 2 not found: {Config.Get(ConfigKeys.SENSOR_2_NAME, "")}";
                Echo(SignalErrorReason);
                return;
            }

            if (Light == null && !string.IsNullOrEmpty(Config.Get(ConfigKeys.LIGHT_NAME, "")))
            {
                Echo($"Light not found: {Config.Get(ConfigKeys.LIGHT_NAME, "")}");
            }
            if (SpeedLcd == null && !string.IsNullOrEmpty(Config.Get(ConfigKeys.SPEED_LCD_NAME, "")))
            {
                Echo($"Speed LCD not found: {Config.Get(ConfigKeys.SPEED_LCD_NAME, "")}");
            }

            IGC.UnicastListener.SetMessageCallback(TAGS.ICS_SERVER2SIGNAL_TAG);

            if (SpeedLcd != null)
            {
                SpeedLcd.ContentType = ContentType.TEXT_AND_IMAGE;
                SpeedLcd.FontSize = 5f;
                SpeedLcd.Alignment = TextAlignment.CENTER;
                SpeedLcd.TextPadding = 0f;
                SpeedLcd.Font = "Monospace";
                SpeedLcd.WriteText("N/A");
            }

            // load from Storage
            string[] tokens = Storage.Split(',');
            if (tokens.Length == 2)
            {
                TrainOnSignalName = tokens[0];
                LastTrainDirection = (TrainDirection)Enum.Parse(typeof(TrainDirection), tokens[1]);
            }
            else
            {
                TrainOnSignalName = null;
                LastTrainDirection = TrainDirection.NONE;
            }

            Echo("Broadcasting blocks to server...");

            SendBroadcastBlocks(
                Me.EntityId.ToString(),
                Config.Get(ConfigKeys.PREVIOUS_BLOCK_ID, ""),
                Config.Get(ConfigKeys.NEXT_BLOCK_ID, "")
            );

        }

        public void Main()
        {
            BroadcastTimer++;
            if (BroadcastTimer >= 600)
            {
                BroadcastTimer = 0;
                SendBroadcastBlocks(
                    Me.EntityId.ToString(),
                    Config.Get(ConfigKeys.PREVIOUS_BLOCK_ID, ""),
                    Config.Get(ConfigKeys.NEXT_BLOCK_ID, "")
                );
            }

            if (UpdateTrainDetection())
            {
                // a train was detected, send a message to the server
                SendTrainDetected(TrainOnSignalName, LastTrainDirection);
            }

            UpdateLight();
            DisplaySpeed();
            DisplayInfos();

            ReadUpcomingMessages();
        }


        private void ReadUpcomingMessages()
        {
            while (IGC.UnicastListener.HasPendingMessage)
            {
                var message = IGC.UnicastListener.AcceptMessage();
                if (message.Tag == TAGS.ICS_SERVER2SIGNAL_TAG)
                {
                    HandleServerMessage(message.Data.ToString());
                }
            }
        }


        public void Save()
        {
            Storage = $"{TrainOnSignalName},{LastTrainDirection}";
        }

        public bool UpdateTrainDetection()
        {
            if (Sensor1 == null || Sensor2 == null)
            {
                return false;
            }

            if (!Sensor1.IsActive && !Sensor2.IsActive)
            {
                // no train detected
                TrainOnSignalName = null;
                return false;
            }

            if (TrainOnSignalName != null)
            {
                // if a train was already detected, we don't want to detect it again until it leaves the signal
                return false;
            }

            // if we get here, it means that at least one of the sensors is active and no train was detected before, so we can detect a new train
            if (Sensor1.IsActive)
            {
                TrainOnSignalName = Sensor1.LastDetectedEntity.Name;
                if (!Sensor2.IsActive)
                {
                    // train is coming from the previous block
                    LastTrainDirection = TrainDirection.FORWARD;
                    return true;
                }
            }
            else if (Sensor2.IsActive)
            {
                TrainOnSignalName = Sensor2.LastDetectedEntity.Name;
                if (!Sensor1.IsActive)
                {
                    // train is coming from the next block
                    LastTrainDirection = TrainDirection.BACKWARD;
                    return true;
                }
            }

            return false; // if both sensors are active, we don't know the direction of the train, so we don't update the direction
        }


        /**
        * Tag : ICS_SERVER2SIGNAL_TAG
        * Format : "SignalStatus,Speed"
        Handle the message sent by the server to update the signal status and speed.
        */
        public void HandleServerMessage(string message)
        {
            var parts = message.Split(',');
            if (parts.Length != 2)
            {
                SignalErrorReason = $"Invalid server message: {message}";
                Echo(SignalErrorReason);
                return;
            }

            Status status;
            if (!Enum.TryParse(parts[0], out status))
            {
                SignalErrorReason = $"Invalid signal status: {parts[0]}";
                Echo(SignalErrorReason);
                return;
            }

            int speed;
            if (!int.TryParse(parts[1], out speed))
            {
                SignalErrorReason = $"Invalid signal speed: {parts[1]}";
                Echo(SignalErrorReason);
                return;
            }

            SignalStatus = status;
            SignalSpeed = speed;
            SignalErrorReason = SignalStatus == Status.ERROR
                ? "No reason provided by the server."
                : null;
        }

        public void UpdateLight()
        {
            // update the signal status and speed
            if (Light != null)
            {
                switch (SignalStatus)
                {
                    case Status.OPENED:
                        Light.Color = Color.Green;
                        Light.BlinkIntervalSeconds = 0f;
                        Light.BlinkLength = 0f;
                        break;
                    case Status.CLOSED:
                        Light.Color = Color.Red;
                        Light.BlinkIntervalSeconds = 0f;
                        Light.BlinkLength = 0f;
                        break;
                    case Status.WARNING:
                        Light.Color = Color.Yellow;
                        Light.BlinkIntervalSeconds = 0f;
                        Light.BlinkLength = 0f;
                        break;
                    case Status.ERROR:
                        Light.Color = Color.Red;
                        Light.BlinkIntervalSeconds = 1.0f;
                        Light.BlinkLength = 50f;
                        break;
                    default:
                        Light.Color = Color.White;
                        break;
                }
            }
        }

        /**
        * Tag : ICS_SIGNAL_BROADCAST_BLOCKS_TAG
        * Format : "Address,PreviousBlockId,NextBlockId"
        Send data to the server about the blocks connected to this signal to register the signal and its blocks in the server database.
        */
        public void SendBroadcastBlocks(string address, string previousBlockId, string nextBlockId)
        {
            var message = $"{address},{previousBlockId},{nextBlockId}";
            IGC.SendBroadcastMessage(TAGS.ICS_SIGNAL_BROADCAST_BLOCKS_TAG, message, TransmissionDistance.TransmissionDistanceMax);
        }

        /**
        * Tag : ICS_SIGNAL2SERVER_TAG
        * Format : "TrainName"
        Send data to the server when a train is detected by this signal.
        */
        public void SendTrainDetected(string trainName, TrainDirection direction)
        {
            string message = $"{trainName},{direction}";
            IGC.SendBroadcastMessage(TAGS.ICS_SIGNAL2SERVER_TAG, message, TransmissionDistance.AntennaRelay);
        }

        public void DisplaySpeed()
        {
            // display the speed on the SpeedLcd if it is not null
            if (SpeedLcd != null)
            {
                SpeedLcd.WriteText(SignalSpeed.ToString());
            }
        }

        public void DisplayInfos()
        {
            // speed and status of the signal in the console and on the programmable block's LCD
            string info = $"Signal status: {SignalStatus}\n" +
                          $"Signal speed: {SignalSpeed}\n" +
                          (SignalStatus == Status.ERROR
                              ? $"Signal error reason: {SignalErrorReason}\n"
                              : string.Empty) +
                          $"Previous block id: {Config.Get(ConfigKeys.PREVIOUS_BLOCK_ID, "N/A")}\n" +
                          $"Next block id: {Config.Get(ConfigKeys.NEXT_BLOCK_ID, "N/A")}\n" +
                          $"Sensor 1: {Sensor1?.CustomName ?? "N/A"}\n" +
                          $"Sensor 2: {Sensor2?.CustomName ?? "N/A"}\n" +
                          $"Light: {Light?.CustomName ?? "N/A"}\n" +
                          $"Train on signal: {TrainOnSignalName ?? "None"}\n" +
                          $"Last train direction: {LastTrainDirection}\n";
            Echo(info);
            Lcd.WriteText(info);
        }
    }
}
