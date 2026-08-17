using Godot;

namespace Ascend.Player;

[GlobalClass]
public partial class ClimbingConfig : Resource
{
    [ExportGroup("R1 Single-Hand Hang")]
    [Export] public float R1ConstraintOriginHeight { get; set; } = 1.25f;
    [Export] public float R1GravityScale { get; set; } = 0.65f;
    [Export] public float R1SlackDistance { get; set; } = 1.10f;
    [Export] public float R1StrongStretchDistance { get; set; } = 1.42f;
    [Export] public float R1HardReachDistance { get; set; } = 1.90f;
    [Export] public float R1TargetClimbSpeed { get; set; } = 3.20f;
    [Export] public float R1ClimbAcceleration { get; set; } = 18f;
    [Export] public float R1TetherStrength { get; set; } = 18f;
    [Export] public float R1StrongTetherMultiplier { get; set; } = 2.5f;
    [Export] public float R1TetherDamping { get; set; } = 7f;
    [Export] public float R1ActiveDrag { get; set; } = 0.8f;
    [Export] public float R1IdleDrag { get; set; } = 4.5f;
    [Export] public float R1MaximumWallNormalY { get; set; } = 0.30f;

    [ExportGroup("R5A Hanging Stability")]
    [Export] public float LoadBearingStartRatio { get; set; } = 0.55f;
    [Export] public float LoadBearingBraking { get; set; } = 32f;
    [Export] public float MaxOutwardStretchSpeed { get; set; } = 3.5f;

    [ExportGroup("R4B Surface Eligibility")]
    // Gates are normal.Y bands: |Y| <= MaxWallNormalY = wall/slope; below the
    // overhang band = overhead; overhead needs Y < -CeilingMinNormalDownY. Grace
    // keeps an attached hand eligible when geometry briefly violates the band.
    [Export] public float OverhangMinNormalDownY { get; set; } = 0.20f;
    [Export] public float CeilingMinNormalDownY { get; set; } = 0.94f;
    [Export] public float HeldAnchorEligibilityGraceTime { get; set; } = 0.12f;

    [ExportGroup("R4B Surface Frame")]
    // Normals within angle of the combined normal blend (SINGLE_SURFACE); larger
    // splits keep a separate per-side transition frame (CROSS_SURFACE). Ceiling
    // frames follow the camera's tangent-forward each tick; wall/slope frame
    // signs remain independent of camera yaw and pitch.
    // T1: ceiling mode uses enter/exit hysteresis so a borderline normal cannot
    // flicker the frame mode between ticks.
    [Export] public float CeilingModeNormalY { get; set; } = 0.94f;
    [Export] public float CeilingModeExitNormalY { get; set; } = 0.86f;
    [Export] public float CrossSurfaceSplitAngle { get; set; } = 35f;
    [Export] public float CrossSurfaceBlendAngle { get; set; } = 5f;

    [ExportGroup("KSM-1 Kinematic Surface Motor")]
    // Active climbing movement path (replaces the R1 tether solver in the tick).
    // No gravity and no spring while attached: the anchor only caps the hard reach,
    // and the body keeps a capsule-derived clearance from the surface plane.
    [Export] public float KsmTargetClimbSpeed { get; set; } = 2.4f;
    [Export] public float KsmClimbAcceleration { get; set; } = 20f;
    [Export] public float KsmClimbDeceleration { get; set; } = 30f;
    [Export] public float KsmClearanceMargin { get; set; } = 0.06f;
    [Export] public float KsmClearanceGain { get; set; } = 8f;
    [Export] public float KsmClearanceCorrectionSpeed { get; set; } = 1.2f;
    [Export] public float KsmReachReturnSpeed { get; set; } = 1.5f;

    [ExportGroup("V2.1 Support Plane")]
    // The attached support plane is probed from the backing wall, not the convex
    // hold, and locked for the attachment. On attach the current clearance is
    // captured as the target when it sits inside [capsule clearance, capsule
    // clearance + max gap], so a safe attach never moves the body; correction
    // only fires on penetration/excess gap and stays speed-limited.
    [Export] public float V2ClearanceMaxGap { get; set; } = 0.40f;
    [Export] public float V2PlaneSwitchAngle { get; set; } = 20f;
    [Export] public float V2SupportProbeDepth { get; set; } = 0.75f;
    [Export] public bool V2AllowLegacySupportFallback { get; set; }

    [ExportGroup("R3 Grab Acquisition")]
    [Export] public float GrabShapeRadius { get; set; } = 0.26f;
    [Export] public float GrabLocalSearchRadius { get; set; } = 0.34f;
    [Export] public float GrabForgivenessTime { get; set; } = 0.14f;
    [Export] public float GrabSearchDistance { get; set; } = 2.10f;
    [Export] public float GrabPerHandBias { get; set; } = 0.28f;
    [Export] public float MaximumSearchAngle { get; set; } = 105f;
    [Export] public float CandidateDeduplicationDistance { get; set; } = 0.08f;
    [Export] public float DirectRayTieBreakScoreTolerance { get; set; } = 0.02f;

    [ExportGroup("Attached Transfer Acquisition")]
    // Attached hands retain their current anchor while this bounded search is
    // sampled.  These values deliberately govern cadence and confirmation,
    // rather than expanding the global hand reach.
    [Export] public float TransferSearchInterval { get; set; } = 0.10f;
    [Export] public float TransferConfirmationTime { get; set; } = 0.16f;
    [Export] public float TransferIntentDeadzone { get; set; } = 0.10f;
    [Export] public float TransferPendingLifetime { get; set; } = 0.24f;

    [ExportGroup("Detection / Legacy Archived Core")]
    [Export] public float HandReachDistance { get; set; } = 1.57f;
    [Export] public float SearchSphereRadius { get; set; } = 0.16f;
    [Export] public Vector3 LeftSearchOffset { get; set; } = new(-0.28f, -0.12f, -0.08f);
    [Export] public Vector3 RightSearchOffset { get; set; } = new(0.28f, -0.12f, -0.08f);
    [Export] public float MaximumBodyDistanceFromAnchor { get; set; } = 1.75f;
    [Export] public float HardBreakReachMargin { get; set; } = 0.10f;
    [Export] public float ShoulderHeight { get; set; } = 1.35f;
    [Export] public float ShoulderHalfWidth { get; set; } = 0.22f;
    [Export] public float ConstraintSlop { get; set; } = 0.04f;
    [Export] public float ConstraintBeta { get; set; } = 0.15f;
    [Export] public float MaxConstraintBiasSpeed { get; set; } = 1.25f;
    [Export] public float ConstraintActivationBlendTime { get; set; } = 0.10f;
    [Export] public float OneHandGravityScale { get; set; } = 0.70f;
    [Export] public float TwoHandGravityScale { get; set; } = 0.45f;
    [Export] public float ClimbMotorAcceleration { get; set; } = 24f;
    [Export] public float ClimbMotorTargetSpeed { get; set; } = 4f;
    [Export] public float ClimbMotorBraking { get; set; } = 14f;
    [Export] public float ClimbMotorStopSpeed { get; set; } = 0.05f;
    [Export] public float ClimbInputDeadzone { get; set; } = 0.10f;
    [Export] public float AttachDuration { get; set; } = 0.12f;
    [ExportGroup("V2.2.1 Attachment Catch")]
    [Export] public float V2AttachCatchDuration { get; set; } = 0.18f;
    [Export] public float V2AttachMaxDownwardSpeed { get; set; } = 2.2f;
    [Export] public float V2AttachMaxTangentialSpeed { get; set; } = 4.0f;
    [Export] public float V2AttachNormalDamping { get; set; } = 10.0f;
    [Export] public float ReleaseDuration { get; set; } = 0.1f;
    [Export] public float CandidateHysteresis { get; set; } = 0.08f;
    [Export] public bool RequireClimbableGroup { get; set; } = true;

    [ExportGroup("Top Out (unchanged)")]
    [Export] public float LedgeMinimumHeight { get; set; } = 0.35f;
    [Export] public float LedgeMaximumHeight { get; set; } = 2.20f;
    [Export] public float LedgeProbeUp { get; set; } = 2.35f;
    [Export] public float LedgeProbeDepth { get; set; } = 0.65f;
    [Export] public float LedgeLandingInset { get; set; } = 0.70f;
    [Export] public float LedgeMinimumTopNormalY { get; set; } = 0.82f;
    [Export] public float LedgeCapsuleRadius { get; set; } = 0.42f;
    [Export] public float LedgeCapsuleHeight { get; set; } = 1.80f;
    [Export] public float LedgeLandingClearance { get; set; } = 0.06f;
    [Export] public float TopOutRiseClearance { get; set; } = 0.12f;
    [Export] public float TopOutRiseSpeed { get; set; } = 3.8f;
    [Export] public float TopOutForwardSpeed { get; set; } = 3.2f;
    [Export] public float TopOutSettleSpeed { get; set; } = 2.5f;
    [Export] public float TopOutPositionTolerance { get; set; } = 0.06f;
    [Export] public float TopOutMaximumDuration { get; set; } = 2.5f;
}
