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
    public static class TAGS
    {
        public const string ICS_SERVER2SIGNAL_TAG           // format : "SignalStatus,Speed"  
         = "SER_SERVER_TO_SIGNAL";                          // triggered when the server wants to update the signal status and speed
        public const string ICS_SIGNAL2SERVER_TAG           // format : "TrainName,TrainDirection"
         = "SER_SIGNAL_TO_SERVER";                          // triggered when a train is detected by the signal
        public const string ICS_SERVER2TRAIN_INFO_TAG       // format : "NextSignalStatus,NextSignalSpeed"
         = "SER_SERVER_TO_TRAIN";                           // triggered when the train pass a signal (to give info about the next signal), and when the next signal status or speed changes
                                                            // a train MUST NOT use these data to determine its speed, it is only for information purposes, the train must always use the speed given by the server
        public const string ICS_SERVER2TRAIN_ORDER_TAG      // format : "key,value" key can be "speed" or "stop", value is the new speed or "true"/"false" for stop
         = "SER_SERVER_TO_TRAIN_ORDER";                     // triggered when the server wants to give an order to a train
                                                            // a train MUST obey these orders, to prevent accidents
        public const string ICS_SIGNAL_BROADCAST_BLOCKS_TAG // format : "Address,PreviousBlockId,NextBlockId"
         = "SER_SIGNAL_BROADCAST_BLOCKS";                   // triggered when a signal is created or updated, to inform the server about the blocks it is connected to
        public const string ICS_SIGNAL_BROADCAST_TRAINS_TAG // format : "Address,Id,Name"
         = "SER_SIGNAL_BROADCAST_TRAINS";                   // triggered when a train is created or updated, to inform the server about itself

    }
    public static class Constants
    {
        public const int ALLOWED_MISSED_MESSAGES = 10;
        public const int MAX_TRAIN_SPEED = 100;
        public const int MAX_TRAIN_SPEED_WARNING = 100;
        public const int MIN_TRAIN_SPEED_WARNING = 10;
        public const int MAX_TRAIN_SPEED_ERROR = 20;
    }

    public enum Status
    {
        ERROR,      // flashing red
        CLOSED,     // full red
        OPENED,     // full green
        WARNING,    // full yellow
    }

    public static class Colors
    {
        public static readonly Color RED = new Color(255, 0, 0);
        public static readonly Color GREEN = new Color(0, 255, 0);
        public static readonly Color YELLOW = new Color(255, 255, 0);
    }

    public enum Order
    {
        STOP,
        SPEED,
    }

    public enum TrainDirection
    {
        NONE,
        FORWARD,
        BACKWARD
    }
}