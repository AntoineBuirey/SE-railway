using Sandbox.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;

namespace IngameScript
{
    public partial class Program : MyGridProgram
    {
        public Program()
        {
            InitializeCommon(false);
        }

        public void Save()
        {
        }

        public void Main(string argument, UpdateType updateSource)
        {
            if (_fatal)
                return;

            BeginCommonRun();

            if (!string.IsNullOrWhiteSpace(argument) && !TryExecuteDoorCommand(argument, true))
                Report("ERROR: Unknown command '" + argument.Trim() + "'.");

            UpdateCommonOutputs();
            EndCommonRun();
        }
    }
}
