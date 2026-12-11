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

        /** format of Storage :
        *  t/{Address},{Id},{Name} // for each train
        *  b/{Id},{Speed},*{TrainsIds}  // for each block
        *  s/{Address},{PreviousBlockId},{NextBlockId} // for each signal

        * the order "trains -> blocks -> signals" is important, because signals need to know about blocks, and blocks need to know about trains
        */


        private readonly Dictionary<long, Train> Trains = new Dictionary<long, Train>();
        private readonly Dictionary<string, Block> Blocks = new Dictionary<string, Block>();
        private readonly Dictionary<long, Signal> Signals = new Dictionary<long, Signal>();
        private readonly List<IMyMessageProvider> Listeners = new List<IMyMessageProvider>();
        private readonly CustomDataStorage Config;

        private readonly IMyTextSurface BlockListLcd;
        private readonly IMyTextSurface TrainListLcd;
        private readonly IMyTextSurface SignalListLcd;

        private readonly IMyTextSurface Lcd;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update100;
            Config = new CustomDataStorage(Me); // read config from CustomData

            Load();
            CleanOldElements();
            RegisterListeners();
            
            Lcd = Me.GetSurface(0);
            Lcd.ContentType = ContentType.TEXT_AND_IMAGE;
            Lcd.FontSize = 1.5f;

            {
                string trainListLcdName;
                if (Config.TryGetValue(ConfigKeys.LCD_BLOCKS_LIST, out trainListLcdName))
                {
                    BlockListLcd = GridTerminalSystem.GetBlockWithName(trainListLcdName) as IMyTextSurface;
                    if (BlockListLcd != null)
                    {
                        BlockListLcd.ContentType = ContentType.TEXT_AND_IMAGE;
                        BlockListLcd.FontSize = 1.0f;
                    }
                }
            }

            {
                string trainListLcdName;
                if (Config.TryGetValue(ConfigKeys.LCD_TRAINS_LIST, out trainListLcdName))
                {
                    TrainListLcd = GridTerminalSystem.GetBlockWithName(trainListLcdName) as IMyTextSurface;
                    if (TrainListLcd != null)
                    {
                        TrainListLcd.ContentType = ContentType.TEXT_AND_IMAGE;
                        TrainListLcd.FontSize = 1.0f;
                    }
                }
            }

            {
                string signalListLcdName;
                if (Config.TryGetValue(ConfigKeys.LCD_SIGNALS_LIST, out signalListLcdName))
                {
                    SignalListLcd = GridTerminalSystem.GetBlockWithName(signalListLcdName) as IMyTextSurface;
                    if (SignalListLcd != null)
                    {
                        SignalListLcd.ContentType = ContentType.TEXT_AND_IMAGE;
                        SignalListLcd.FontSize = 1.0f;
                    }
                }
            }
        }

        private void CleanOldElements()
        {
            // remove blocks that have no entrances and no exits
            var blocksToRemove = Blocks.Values.Where(b => b.GetEntrances().Count == 0 && b.GetExits().Count == 0).ToList();
            foreach (var block in blocksToRemove)
            {
                Blocks.Remove(block.Id);
            }
        }

        private void RegisterListeners()
        {
            Listeners.Add(IGC.RegisterBroadcastListener(TAGS.ICS_SIGNAL_BROADCAST_BLOCKS_TAG));
            Listeners.Add(IGC.RegisterBroadcastListener(TAGS.ICS_SIGNAL_BROADCAST_TRAINS_TAG));
            Listeners.Add(IGC.RegisterBroadcastListener(TAGS.ICS_SIGNAL2SERVER_TAG));
        }

        public void Load()
        {
            // load trains, blocks and signals from Storage
            string[] lines = Storage.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                if (line.StartsWith("t/"))
                {
                    Train train = Train.FromString(IGC, line.Substring(2));
                    Trains[train.Id] = train;
                }
                else if (line.StartsWith("b/"))
                {
                    Block block = Block.FromString(line.Substring(2), Trains);
                    Blocks[block.Id] = block;
                    Echo($"Loaded block {block.Id} with speed {block.Speed} m/s");
                    Echo($"Raw line: {line}");
                }
                else if (line.StartsWith("s/"))
                {
                    Signal signal = Signal.FromString(IGC,
                        line.Substring(2),
                        Blocks,
                        Config
                    );
                    Signals[signal.Address] = signal;
                }
            }
        }

        public void Save()
        {
            // save trains, blocks and signals to Storage
            StringBuilder sb = new StringBuilder();
            foreach (Train train in Trains.Values)
            {
                sb.AppendLine($"t/{train}");
            }
            foreach (Block block in Blocks.Values)
            {
                sb.AppendLine($"b/{block}");
            }
            foreach (Signal signal in Signals.Values)
            {
                sb.AppendLine($"s/{signal}");
            }
            Storage = sb.ToString();
        }

        

        public void Main(string argument)
        {
            Config.Update();
            if (argument == "reset")
            {
                Trains.Clear();
                Blocks.Clear();
                Signals.Clear();
                Save();
                return;
            }

            UpdateBroadcastCallbacks();

            DisplayInfos();

            foreach (var signal in Signals.Values)
            {
                signal.Update();
            }
        }

        private void UpdateBroadcastCallbacks()
        {
            foreach (var listener in Listeners)
            {
                while (listener.HasPendingMessage)
                {
                    MyIGCMessage message = listener.AcceptMessage();
                    string messageData = message.Data.ToString();
                    if (message.Tag == TAGS.ICS_SIGNAL_BROADCAST_BLOCKS_TAG)
                    {
                        Signal.HandleBroadcast(IGC, messageData, Blocks, Config, Signals);
                    }
                    else if (message.Tag == TAGS.ICS_SIGNAL_BROADCAST_TRAINS_TAG)
                    {
                        Train.HandleBroadcast(IGC, messageData, Trains);
                    }
                    else if (message.Tag == TAGS.ICS_SIGNAL2SERVER_TAG)
                    {
                        if (Signals.ContainsKey(message.Source))
                        {
                            Signal signal = Signals[message.Source];
                            signal.HandleUpdate(messageData, Trains);
                        }
                    }
                }
            }
        }
    
        private void DisplayInfos()
        {
            // display the number of trains, blocks and signals on the programmable block's LCD and in the terminal
            string info = $"Trains: {Trains.Count}\nBlocks: {Blocks.Count}\nSignals: {Signals.Count}";
            Echo(info);
            Lcd.WriteText(info);

            if (BlockListLcd != null)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine($"Blocks ({Blocks.Count}):");
                foreach (var block in Blocks.Values)
                {
                    sb.AppendLine($"- {block.Id} : {block.Speed} m/s");
                    sb.AppendLine($"  Entrances: {string.Join(", ", block.GetEntrances().Select(e => e.Address))}");
                    sb.AppendLine($"  Exits: {string.Join(", ", block.GetExits().Select(e => e.Address))}");
                }
                BlockListLcd.WriteText(sb.ToString());
            }

            if (TrainListLcd != null)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine($"Trains ({Trains.Count}):");
                foreach (var train in Trains.Values)
                {
                    sb.AppendLine($"- {train.Id} : {train.Name}");
                }
                TrainListLcd.WriteText(sb.ToString());
            }

            if (SignalListLcd != null)
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine($"Signals ({Signals.Count}):");
                foreach (var signal in Signals.Values)
                {
                    sb.AppendLine($"- {signal.Address} :");
                    sb.AppendLine($"  Status : {signal.GetStatus()}");
                    sb.AppendLine($"  Last contact: {signal.LastContact}");
                }
                SignalListLcd.WriteText(sb.ToString());
            }
        }
    }
}
