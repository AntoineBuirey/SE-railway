using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;

namespace IngameScript
{
    public sealed class Program : MyGridProgram
    {
        private const string SensorName = "Capteur";
        private readonly HashSet<long> _detectedEntityIds = new HashSet<long>();
        private readonly HashSet<long> _entitiesDetectedLastScan = new HashSet<long>();
        private readonly List<MyDetectedEntityInfo> _detectedEntities = new List<MyDetectedEntityInfo>();

        public Program()
        {
            LoadEntityIds();
            Runtime.UpdateFrequency = UpdateFrequency.Update100;
        }

        public void Main(string argument, UpdateType updateSource)
        {
            if (string.Equals(argument.Trim(), "reset", StringComparison.OrdinalIgnoreCase))
            {
                _detectedEntityIds.Clear();
                _entitiesDetectedLastScan.Clear();
                SaveEntityIds();
                EchoEntityIds();
                return;
            }

            IMySensorBlock sensor = GridTerminalSystem.GetBlockWithName(SensorName) as IMySensorBlock;
            if (sensor == null)
            {
                Echo("ERREUR: capteur \"" + SensorName + "\" introuvable.");
                EchoEntityIds();
                return;
            }

            _detectedEntities.Clear();
            sensor.DetectedEntities(_detectedEntities);

            bool hasChangedEntity = false;
            HashSet<long> entitiesDetectedThisScan = new HashSet<long>();
            foreach (MyDetectedEntityInfo entity in _detectedEntities)
            {
                if (!entitiesDetectedThisScan.Add(entity.EntityId))
                    continue;

                if (_entitiesDetectedLastScan.Contains(entity.EntityId))
                    continue;

                if (!_detectedEntityIds.Remove(entity.EntityId))
                    _detectedEntityIds.Add(entity.EntityId);

                hasChangedEntity = true;
            }

            _entitiesDetectedLastScan.Clear();
            foreach (long entityId in entitiesDetectedThisScan)
                _entitiesDetectedLastScan.Add(entityId);

            if (hasChangedEntity)
                SaveEntityIds();

            EchoEntityIds();
        }

        private void LoadEntityIds()
        {
            if (string.IsNullOrWhiteSpace(Storage))
                return;

            string[] lines = Storage.Split('\n');
            foreach (string line in lines)
            {
                long entityId;
                if (long.TryParse(line.Trim(), out entityId))
                    _detectedEntityIds.Add(entityId);
            }
        }

        private void SaveEntityIds()
        {
            Storage = string.Join("\n", _detectedEntityIds);
        }

        private void EchoEntityIds()
        {
            Echo("Entites detectees (" + _detectedEntityIds.Count + "):");
            foreach (long entityId in _detectedEntityIds)
                Echo(entityId.ToString());
        }
    }
}