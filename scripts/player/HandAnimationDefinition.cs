using System.Collections.Generic;
using Godot;

namespace Ascend.Player;

[GlobalClass]
public partial class HandAnimationDefinition : Resource
{
    [Export] public string Name { get; set; } = string.Empty;
    [Export] public HandAnimationState State { get; set; } = HandAnimationState.Idle;
    [Export] public string AtlasId { get; set; } = string.Empty;
    [Export] public int StartFrame { get; set; } = 0;
    [Export] public int EndFrame { get; set; } = 0;
    [Export] public float FrameRate { get; set; } = 30f;
    [Export] public bool Loop { get; set; } = false;
    [Export] public bool MirrorForLeftHand { get; set; } = true;
    [Export] public AnimationStatus Status { get; set; } = AnimationStatus.READY;

    public int FrameCount => EndFrame - StartFrame + 1;
    public float Duration => FrameCount / FrameRate;

    public int GetFrameAtTime(float time)
    {
        if (FrameCount <= 0) return StartFrame;
        if (!Loop)
        {
            int frame = StartFrame + (int)(time * FrameRate);
            return Mathf.Clamp(frame, StartFrame, EndFrame);
        }
        else
        {
            int frame = StartFrame + (int)(time * FrameRate) % FrameCount;
            return Mathf.Clamp(frame, StartFrame, EndFrame);
        }
    }
}

public enum AnimationStatus
{
    READY,
    PARTIAL,
    MISSING
}
