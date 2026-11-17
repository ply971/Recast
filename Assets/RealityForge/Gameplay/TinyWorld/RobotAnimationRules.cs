namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>Picks the animation for a robot state. Pure, so the state-to-animation mapping is unit tested.</summary>
    public static class RobotAnimationRules
    {
        public static RobotAnimation Select(RobotState state, bool jumping)
        {
            // Freezing wins over a jump in progress: a paused robot must not look like it is moving.
            if (state == RobotState.Paused) return RobotAnimation.Frozen;
            if (jumping) return RobotAnimation.Jump;
            switch (state)
            {
                case RobotState.Walking: return RobotAnimation.Walk;
                case RobotState.Arrived: return RobotAnimation.Goal;
                default: return RobotAnimation.Idle;
            }
        }
    }
}
