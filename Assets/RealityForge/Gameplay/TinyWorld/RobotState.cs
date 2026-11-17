namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>What the Tiny World robot is doing. RobotNavigator owns the transitions.</summary>
    public enum RobotState
    {
        /// <summary>No goal.</summary>
        Idle,

        /// <summary>Following a path, or stepping out of an obstacle that appeared under it.</summary>
        Walking,

        /// <summary>Every route to the goal is blocked. Waits and retries when the field changes.</summary>
        Blocked,

        /// <summary>No desk known yet, or it was lost. Waits.</summary>
        NoSurface,

        /// <summary>AR tracking is lost or the game is paused. Frozen in place until it recovers.</summary>
        Paused,

        /// <summary>Just reached the goal. The goal animation plays, then the robot is idle.</summary>
        Arrived,
    }
}
