namespace Ascend.Player;

// Extension point only. Real hand animation clips are intentionally not part of this prototype.
public enum HandAnimationState
{
    Hidden,
    Idle,
    Reach,
    Contact,
    Grab,
    Hold,
    Release,
    Return,
    FailedGrab,
    ToolUse,
    LedgeReach,
    LedgeGrab,
    LedgePull
}

