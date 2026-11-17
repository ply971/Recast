namespace RealityForge.Core
{
    /// <summary>
    /// The play area of the mode that is open (S7-T06). In Ground mode the AR rig shrinks the real world
    /// <see cref="GroundScale"/> times (it scales the XR Origin down), so a few meters of floor or lawn become the same
    /// play space the games are tuned for on a desk, and every game piece looks that many times bigger. Game code keeps
    /// working in its usual units and only uses this for words such as "desk" or "ground".
    /// </summary>
    public static class PlaySpace
    {
        /// <summary>Real meters per game unit in Ground mode.</summary>
        public const float GroundScale = 4f;

        /// <summary>Set by the AR rig when a mode opens, from the settings. Desk until then.</summary>
        public static PlayArea Area { get; set; } = PlayArea.Desk;

        /// <summary>Real meters per game unit for an area.</summary>
        public static float RealMetersPerUnit(PlayArea area) => area == PlayArea.Ground ? GroundScale : 1f;

        /// <summary>A game distance as real centimeters for hints, rounded: 0.05 is "5" on a desk and "20" on the ground.</summary>
        public static string Centimeters(float gameUnits) => (gameUnits * 100f * RealMetersPerUnit(Area)).ToString("0");

        /// <summary>The surface the player plays on, in lower case: "desk" or "ground".</summary>
        public static string Surface => Area == PlayArea.Ground ? "ground" : "desk";
    }
}
