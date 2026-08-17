using Godot;

namespace Ascend.Player;

public partial class PlayerLook : Node
{
    private Node3D? _body;
    private Node3D? _head;
    private Camera3D? _camera;
    private MovementConfig? _config;
    private PlayerMovement? _movement;
    private float _pitch;

    public void Initialize(Node3D body, Node3D head, Camera3D camera, MovementConfig config, PlayerMovement movement)
    {
        _body = body;
        _head = head;
        _camera = camera;
        _config = config;
        _movement = movement;
        camera.Fov = config.BaseFov;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_body is null || _head is null || _config is null || GetTree().Paused) return;
        if (@event is InputEventMouseMotion mouse && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _body.RotateY(-mouse.Relative.X * _config.MouseSensitivity);
            _pitch = Mathf.Clamp(_pitch - mouse.Relative.Y * _config.MouseSensitivity,
                Mathf.DegToRad(_config.MinimumPitch), Mathf.DegToRad(_config.MaximumPitch));
            _head.Rotation = new Vector3(_pitch, 0, 0);
        }
    }

    public override void _Process(double delta)
    {
        if (_camera is null || _config is null || _movement is null) return;
        float target = _movement.IsSprinting ? _config.SprintFov : _config.BaseFov;
        _camera.Fov = Mathf.MoveToward(_camera.Fov, target, _config.FovChangeSpeed * (float)delta);
    }
}

