using Godot;

namespace Ascend.Player;

public partial class PlayerRespawn : Node
{
    private CharacterBody3D? _body;
    private PlayerMovement? _movement;
    private PlayerHealth? _health;
    private MovementConfig? _config;
    private PlayerClimbing? _climbing;
    private PlayerTopOut? _topOut;
    private Vector3 _spawn;

    public void Initialize(CharacterBody3D body, PlayerMovement movement, PlayerHealth health, MovementConfig config,
        PlayerClimbing traversal, PlayerTopOut? topOut = null)
    {
        _body = body;
        _movement = movement;
        _health = health;
        _config = config;
        _climbing = traversal;
        _topOut = topOut;
        _spawn = body.GlobalPosition;
    }

    public void SetSpawn(Vector3 spawn) => _spawn = spawn;

    public override void _PhysicsProcess(double delta)
    {
        if (_body is null || _config is null) return;
        if (Input.IsActionJustPressed("respawn")) Respawn(false);
        if (_body.GlobalPosition.Y < _config.FallRespawnHeight) Respawn(true);
    }

    public void Respawn(bool fromFall)
    {
        if (_body is null || _movement is null || _health is null) return;
        if (fromFall)
        {
            _health.Damage(35f, "Fall into the shaft");
            if (_health.IsDead) return;
        }
        _climbing?.ForceReset();
        _topOut?.ForceReset();
        _body.GlobalPosition = _spawn;
        _movement.ResetMotion();
    }
}
