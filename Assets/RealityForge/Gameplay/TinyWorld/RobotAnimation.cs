namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>The robot's placeholder animations (procedural until the art pass).</summary>
    public enum RobotAnimation
    {
        /// <summary>Standing, breathing gently. Also used while blocked or waiting for the desk.</summary>
        Idle,

        /// <summary>Bobbing and swaying while it walks.</summary>
        Walk,

        /// <summary>A hop: off an obstacle that appeared under it, or on a jump pad.</summary>
        Jump,

        /// <summary>The goal dance after reaching the flag.</summary>
        Goal,

        /// <summary>Tracking lost or game paused: no motion at all, so nothing suggests it is still walking.</summary>
        Frozen,
    }
}
