using Godot;
using Ascend.Player;

public partial class ReproPlayerController : CharacterBody3D
{
    private string _smoke = ""; private int _smokeTicks; private Vector3 _smokeStart;
    private float _smokeMaxDelta; private string _smokeAnchorStart="none", _smokeAnchorEnd="none", _smokeSupportStart="none", _smokeSupportEnd="none", _smokePatchStart="none", _smokePatchEnd="none";
    private int _smokeAnchorCommits, _smokeTransferCommits;
    private bool _smokeAttached;
    private Vector3 _smokeBaselinePosition;
    private string _smokeBaselineAnchor="none", _smokeBaselineSupport="none", _smokeBaselinePatch="none";
    private float _smokeRequestedDistance;
    private bool _firstPhysics;
    private bool _chainMarkersPrinted;
    [Export] public MovementConfig? Config { get; set; }
    [Export] public ClimbingConfig? ClimbingConfig { get; set; }
    public PlayerMovement Movement { get; private set; } = null!;
    public PlayerClimbing Climbing { get; private set; } = null!;
    public ClimbingBodyController BodyController { get; private set; } = null!;
    public PlayerTopOut TopOut { get; private set; } = null!;
    public TraversalIntentResolver TraversalResolver { get; private set; } = null!;
    public Camera3D Camera { get; private set; } = null!;
    public PlayerHealth Health { get; private set; } = null!;
    public override void _Ready()
    {
        Config ??= GD.Load<MovementConfig>("res://data/player/DefaultMovementConfig.tres");
        ClimbingConfig ??= GD.Load<ClimbingConfig>("res://data/player/ClimbingConfig.tres");
        Camera = GetNode<Camera3D>("Head/Camera3D");
        Movement = GetNode<PlayerMovement>("PlayerMovement");
        Climbing = GetNode<PlayerClimbing>("PlayerClimbing");
        BodyController = GetNode<ClimbingBodyController>("ClimbingBodyController");
        Health = new PlayerHealth { Name = "TechnicalPlayerHealth" }; AddChild(Health);
        BodyController.Initialize(this, ClimbingConfig!);
        Climbing.Initialize(this, Camera, Health, ClimbingConfig!, BodyController);
        TopOut = new PlayerTopOut { Name = "PlayerTopOut" }; AddChild(TopOut);
        TopOut.Initialize(this, Climbing, ClimbingConfig!);
        TraversalResolver = new TraversalIntentResolver();
        Movement.Initialize(this, GetNode<Node3D>("Head"), Camera, Config!, Climbing, TopOut);
        Climbing.SetPhysicsProcess(false);
        GD.Print("REPRO_PLAYER_READY");
    }
    public override void _PhysicsProcess(double delta)
    {
        if (!_firstPhysics) { _firstPhysics = true; GD.Print($"FIRST_PLAYER_PHYSICS paused={GetTree().Paused} process_mode={ProcessMode}"); }
        bool markChain = _smoke != "" && !_chainMarkersPrinted;
        if (markChain) GD.Print("CHAIN_BEFORE_CLIMBING");
        Climbing.PhysicsTick(delta);
        if (markChain) GD.Print("CHAIN_AFTER_CLIMBING");
        var selection = TraversalResolver.Resolve(Climbing, Movement, TopOut, Camera, this);
        if (markChain) GD.Print("CHAIN_AFTER_RESOLVE");
        Climbing.CommitResolvedTraversalCandidate(selection);
        if (markChain) GD.Print("CHAIN_AFTER_COMMIT");
        TopOut.SetResolverSelection(selection);
        TopOut.PhysicsTick(delta);
        if (markChain) GD.Print("CHAIN_AFTER_TOPOUT");
        Movement.PhysicsTick(delta);
        if (markChain) GD.Print("CHAIN_AFTER_MOVEMENT");
        Climbing.PostMovementTick();
        TopOut.PostMovementTick();
        Movement.SyncClimbingMotionMode();
        if (markChain) { GD.Print("CHAIN_AFTER_SYNC"); _chainMarkersPrinted = true; }
    }

    public void BeginSmoke(string mode)
    {
        _smoke=mode; _smokeTicks=0; _smokeMaxDelta=0; _smokeStart=GlobalPosition;
        _smokeAttached=false; _chainMarkersPrinted=false; _smokeRequestedDistance=0f;
        Camera.GlobalRotation = Vector3.Zero;
        _smokeAnchorStart=Climbing.AnchorPosition.ToString(); _smokeSupportStart=Movement.SupportId; _smokePatchStart=Movement.SupportPatchId;
    }
    public void TickSmoke()
    {
        if (_smoke=="") return; _smokeTicks++;
        if (_smokeTicks == 1) { Input.ActionPress("grab_left"); if (_smoke == "--smoke-edge-transfer-negative") Input.ActionPress("move_forward"); }
        _smokeMaxDelta=Mathf.Max(_smokeMaxDelta, Movement.PositionDelta.Length());
        _smokeRequestedDistance += Movement.RequestedVelocity.Length() / (float)Engine.PhysicsTicksPerSecond;
        if (!_smokeAttached && Climbing.LeftHand.IsAttached)
        {
            _smokeAttached = true; _smokeBaselinePosition = GlobalPosition;
            _smokeBaselineAnchor = Climbing.AnchorPosition.ToString();
            var attachedSupport = ClimbingSupportResolver.Resolve(Climbing.LeftHand.Collider, Climbing.LeftHand.AnchorPoint, Climbing.LeftHand.AnchorNormal);
            _smokeBaselineSupport = attachedSupport.SupportId;
            _smokeBaselinePatch = attachedSupport.PatchId;
            GD.Print($"SMOKE_ACQUIRE attached=true candidate_generated={Climbing.Detector.LeftDiagnostics.GeneratedTotal} validated={Climbing.Detector.LeftDiagnostics.ValidatedCount} support={Movement.SupportId} patch={Movement.SupportPatchId} anchor={Climbing.AnchorPosition} normal={Climbing.SurfaceNormal}");
        }
        _smokeAnchorCommits=Climbing.AttachedAnchorAdvanceCommits; _smokeTransferCommits=Climbing.AttachedTransferCommits;
        _smokeAnchorEnd=Climbing.AnchorPosition.ToString();
        var currentSupport = ClimbingSupportResolver.Resolve(Climbing.LeftHand.Collider, Climbing.LeftHand.AnchorPoint, Climbing.LeftHand.AnchorNormal);
        _smokeSupportEnd = currentSupport.SupportId; _smokePatchEnd = currentSupport.PatchId;
        bool changed=_smokeAttached && (_smokeBaselineAnchor!=_smokeAnchorEnd || _smokeBaselineSupport!=_smokeSupportEnd || _smokeBaselinePatch!=_smokePatchEnd);
        if (_smoke=="--smoke-grab-only-negative" && !_smokeAttached && _smokeTicks>=120) FinishSmoke("SETUP_FAIL", $"attach=false generated={Climbing.Detector.LeftDiagnostics.GeneratedTotal} validated={Climbing.Detector.LeftDiagnostics.ValidatedCount}",1);
        if (_smoke=="--smoke-grab-only-negative" && _smokeAttached && _smokeTicks>=240 && (changed || Climbing.AttachedAnchorAdvanceCommits>0 || Climbing.AttachedTransferCommits>0 || _smokeMaxDelta>0.5f)) FinishSmoke("KNOWN_FAIL", $"start={_smokeBaselinePosition} end={GlobalPosition} displacement={GlobalPosition.DistanceTo(_smokeBaselinePosition):0.000} max_delta={_smokeMaxDelta:0.000} anchor={_smokeBaselineAnchor}->{_smokeAnchorEnd} support={_smokeBaselineSupport}->{_smokeSupportEnd} patch={_smokeBaselinePatch}->{_smokePatchEnd} anchor_commits={_smokeAnchorCommits} transfer_commits={_smokeTransferCommits}",0);
        if (_smoke=="--smoke-grab-only-negative" && _smokeAttached && _smokeTicks>=240) FinishSmoke("NOT_REPRODUCED", $"attached=true displacement={GlobalPosition.DistanceTo(_smokeBaselinePosition):0.000} max_delta={_smokeMaxDelta:0.000}",1);
        if (_smoke=="--smoke-edge-transfer-negative" && _smokeAttached && _smokeTicks>=240 && changed)
        {
            bool crossed=(_smokeStart.Y)*(GlobalPosition.Y)<0f || (_smokeStart.X-6f)*(GlobalPosition.X-6f)<0f; float requested=_smokeRequestedDistance; float realized=GlobalPosition.DistanceTo(_smokeBaselinePosition);
            string result=!crossed ? "KNOWN_FAIL" : (_smokeMaxDelta>0.5f ? "KNOWN_FAIL teleport-like" : "NOT_REPRODUCED"); FinishSmoke(result,$"start={_smokeStart} end={GlobalPosition} collider={_smokeSupportStart}->{_smokeSupportEnd} patch={_smokePatchStart}->{_smokePatchEnd} normal={Climbing.SurfaceNormal} transfer_commits={_smokeTransferCommits} requested_distance={requested:0.000} realized_distance={realized:0.000} max_delta={_smokeMaxDelta:0.000} crossed_edge={crossed}",result.StartsWith("KNOWN")?0:1);
        }
        if (_smoke=="--smoke-edge-transfer-negative" && !_smokeAttached && _smokeTicks>=120)
            FinishSmoke("SETUP_FAIL", $"attach=false generated={Climbing.Detector.LeftDiagnostics.GeneratedTotal} validated={Climbing.Detector.LeftDiagnostics.ValidatedCount}",1);
        if (_smokeTicks>=(_smoke=="--smoke-edge-transfer-negative"?600:300))
        {
            bool crossed=(_smokeStart.Y)*(GlobalPosition.Y)<0f || (_smokeStart.X-6f)*(GlobalPosition.X-6f)<0f;
            string edgeMetrics=$"timeout ticks={_smokeTicks} start={_smokeStart} end={GlobalPosition} displacement={GlobalPosition.DistanceTo(_smokeStart):0.000} collider={_smokeBaselineSupport}->{_smokeSupportEnd} patch={_smokeBaselinePatch}->{_smokePatchEnd} requested_distance={_smokeRequestedDistance:0.000} realized_distance={GlobalPosition.DistanceTo(_smokeBaselinePosition):0.000} max_delta={_smokeMaxDelta:0.000} crossed_edge={crossed} anchor_commits={_smokeAnchorCommits} transfer_commits={_smokeTransferCommits}";
            FinishSmoke("NOT_REPRODUCED",edgeMetrics,1);
        }
    }
    private void FinishSmoke(string result,string metrics,int code){ Input.ActionRelease("grab_left"); Input.ActionRelease("move_forward"); GD.Print($"{_smoke}: {result} {metrics}"); GetTree().Quit(code); _smoke=""; }
    public void AbortSmokeTimeout() { if (_smoke != "") FinishSmoke("TIMEOUT", $"ticks={_smokeTicks} start={_smokeStart} end={GlobalPosition} max_delta={_smokeMaxDelta:0.000} anchor_commits={_smokeAnchorCommits} transfer_commits={_smokeTransferCommits}", 1); }
    public void ResetToStart() { GlobalPosition = new Vector3(0, 1, 3); Velocity = Vector3.Zero; Climbing.ForceReset(); }
    public string Telemetry => $"LMB/RMB hands | anchor commits={Climbing.AttachedAnchorAdvanceCommits} transfer commits={Climbing.AttachedTransferCommits}\nrequested={Movement.RequestedVelocity} realized={Movement.RealizedRetainedVelocity} delta={Movement.PositionDelta}\nposition={GlobalPosition} patch={Climbing.PendingTransferPatchId}";
    public string AcquisitionTelemetry => $"acquisition L={Climbing.Detector.LeftDiagnostics.GeneratedTotal}/{Climbing.Detector.LeftDiagnostics.ValidatedCount} " +
        $"R={Climbing.Detector.RightDiagnostics.GeneratedTotal}/{Climbing.Detector.RightDiagnostics.ValidatedCount}";
    public string GetTelemetry() => Telemetry;
}
