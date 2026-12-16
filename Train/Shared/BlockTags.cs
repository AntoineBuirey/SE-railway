using System.Collections.Generic;

namespace IngameScript
{
    public static class BlockTags
    {

        /// <summary>
        /// Tag used to identify train door blocks.
        /// </summary>
        public const string TrainDoor = "(train door)";
        /// <summary>
        /// Tag used to identify train light blocks.
        /// Does not include interior lights, only front and rear lights, which are used for signaling and visibility.
        /// </summary>
        public const string TrainLight = "(train light)";
        /// <summary>
        /// Tag used to identify train coupler blocks.
        /// A coupler is used to connect two train elements together.
        /// </summary>
        public const string TrainCoupler = "(train coupler)";
        /// <summary>
        /// Tag used to identify train connector blocks.
        /// A connector is used to rigidly connect a train element, and for recharging it.
        /// </summary>
        public const string TrainConnector = "(train connector)";
        /// <summary>
        /// Tag used to identify train wheel blocks.
        /// </summary>
        public const string TrainWheel = "(train wheel)";
        /// <summary>
        /// Tag used to identify train control blocks.
        /// </summary>
        public const string TrainControl = "(train control)";



        public const string Left = "(left)";
        public const string Right = "(right)";
        public const string Front = "(front)";
        public const string Rear = "(rear)";
        public const string Top = "(top)";
        public const string Bottom = "(bottom)";

        public const string Auto = "(auto)";
        public const string Manual = "(manual)";

        /// <summary>
        /// Tag used to identify locomotive display programmable blocks.
        /// </summary>
        public const string LocoDisplay = "(loco display)";
        /// <summary>
        /// Tag used to identify locomotive blocks.
        /// </summary>
        public const string Loco = "(loco)";
        /// <summary>
        /// Tag used to identify wagon blocks.
        /// </summary>
        public const string Wagon = "(wagon)";
    }
}