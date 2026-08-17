using Godot;

namespace Ascend.Player;

public partial class LedgeDetector : Node
{
    [Export] public LedgeTraversalConfig? Config { get; set; }

    private CharacterBody3D? _body;
    private Node3D? _head;
    private LedgeTraversalConfig _effectiveConfig = null!;

    // RayCast для детекции передней поверхности
    private RayCast3D? _forwardRay;
    // RayCast для детекции верхней поверхности
    private RayCast3D? _topRay;
    // RayCast для проверки траектории
    private RayCast3D? _trajectoryRay;
    // ShapeCast для проверки капсулы
    private ShapeCast3D? _clearanceCast;

    private readonly CapsuleShape3D _capsuleShape = new();

    public void Initialize(CharacterBody3D body, Node3D head, LedgeTraversalConfig config)
    {
        _body = body;
        _head = head;
        Config = config;
        _effectiveConfig = config;

        SetupRayCasts();
    }

    private void SetupRayCasts()
    {
        if (_body is null) return;

        // Forward ray - детектирует вертикальную поверхность
        _forwardRay = new RayCast3D
        {
            Name = "LedgeForwardRay",
            Enabled = false,
            CollisionMask = 1, // World layer
            TargetPosition = new Vector3(0, 0, -_effectiveConfig.ForwardDetectionDistance),
            CollideWithAreas = false,
            CollideWithBodies = false
        };
        _body.AddChild(_forwardRay);

        // Top ray - детектирует верхний край
        _topRay = new RayCast3D
        {
            Name = "LedgeTopRay",
            Enabled = false,
            CollisionMask = 1,
            TargetPosition = new Vector3(0, _effectiveConfig.TopProbeHeight, 0),
            CollideWithAreas = false,
            CollideWithBodies = false
        };
        _body.AddChild(_topRay);

        // Trajectory ray - проверяет траекторию подтягивания
        _trajectoryRay = new RayCast3D
        {
            Name = "LedgeTrajectoryRay",
            Enabled = false,
            CollisionMask = 1,
            CollideWithAreas = false,
            CollideWithBodies = false
        };
        _body.AddChild(_trajectoryRay);

        // ShapeCast для проверки места капсулы
        _clearanceCast = new ShapeCast3D
        {
            Name = "LedgeClearanceCast",
            Enabled = false,
            CollisionMask = 1,
            Shape = new CapsuleShape3D
            {
                Radius = 0.42f,
                Height = 1.8f
            },
            CollideWithAreas = false,
            CollideWithBodies = false
        };
        _body.AddChild(_clearanceCast);

        // Настраиваем капсулу для проверки клиренса
        _capsuleShape.Radius = 0.42f;
        _capsuleShape.Height = 1.8f;
    }

    public LedgeDetectionResult DetectLedge()
    {
        if (_body is null || _head is null || _effectiveConfig is null)
            return LedgeDetectionResult.Invalid("Not initialized");

        if (_body.IsOnFloor())
            return LedgeDetectionResult.Invalid("Player is grounded");

        // Получаем направление взгляда игрока
        Vector3 forward = -_head.GlobalBasis.Z;
        forward.Y = 0;
        forward = forward.Normalized();

        // Проверяем угол между направлением движения и взглядом
        Vector3 velocityDir = new Vector3(_body.Velocity.X, 0, _body.Velocity.Z).Normalized();
        if (velocityDir != Vector3.Zero)
        {
            float angle = Mathf.Clamp(forward.Dot(velocityDir), -1f, 1f);
            float angleDegrees = Mathf.Acos(angle) * Mathf.RadToDeg(1);
            if (angleDegrees > _effectiveConfig.MaximumFacingAngle)
                return LedgeDetectionResult.Invalid("Not facing ledge");
        }

        // === Фаза 1: Детекция передней поверхности ===
        if (_forwardRay is null)
            return LedgeDetectionResult.Invalid("Forward ray not available");

        _forwardRay.GlobalPosition = _body.GlobalPosition + new Vector3(0, 0.9f, 0);
        _forwardRay.TargetPosition = forward * _effectiveConfig.ForwardDetectionDistance;
        _forwardRay.ForceRaycastUpdate();

        if (!_forwardRay.IsColliding())
            return LedgeDetectionResult.Invalid("No forward surface");

        Vector3 wallContactPoint = _forwardRay.GetCollisionPoint();
        Vector3 wallNormal = _forwardRay.GetCollisionNormal();

        // Проверяем что поверхность почти вертикальная
        if (Mathf.Abs(wallNormal.Y) > 0.3f)
            return LedgeDetectionResult.Invalid("Surface not vertical enough");

        // === Фаза 2: Детекция верхнего края ===
        if (_topRay is null)
            return LedgeDetectionResult.Invalid("Top ray not available");

        // Позиционируем top ray на точке контакта с стеной
        _topRay.GlobalPosition = wallContactPoint;
        _topRay.TargetPosition = new Vector3(0, _effectiveConfig.TopProbeHeight, 0);
        _topRay.ForceRaycastUpdate();

        if (!_topRay.IsColliding())
            return LedgeDetectionResult.Invalid("No ledge top surface");

        Vector3 ledgeTopPoint = _topRay.GetCollisionPoint();
        Vector3 topSurfaceNormal = _topRay.GetCollisionNormal();

        // Проверяем нормаль верхней поверхности
        if (topSurfaceNormal.Y < _effectiveConfig.MinimumSurfaceNormalY)
            return LedgeDetectionResult.Invalid("Top surface too steep");

        // === Фаза 3: Вычисляем высоту края ===
        float ledgeHeight = ledgeTopPoint.Y - _body.GlobalPosition.Y;

        if (ledgeHeight < _effectiveConfig.MinimumLedgeHeight)
            return LedgeDetectionResult.Invalid("Ledge too low");

        if (ledgeHeight > _effectiveConfig.MaximumLedgeHeight)
            return LedgeDetectionResult.Invalid("Ledge too high");

        // === Фаза 4: Проверяем расстояние до края ===
        float distanceToLedge = new Vector2(
            wallContactPoint.X - _body.GlobalPosition.X,
            wallContactPoint.Z - _body.GlobalPosition.Z
        ).Length();

        if (distanceToLedge > _effectiveConfig.ForwardDetectionDistance)
            return LedgeDetectionResult.Invalid("Ledge too far");

        // === Фаза 5: Вычисляем конечную позицию ===
        Vector3 finalPullPosition = CalculateFinalPosition(ledgeTopPoint, topSurfaceNormal);

        // === Фаза 6: Проверяем клиренс капсулы ===
        if (!CheckCharacterClearance(finalPullPosition))
            return LedgeDetectionResult.Invalid("No clearance for character");

        // === Фаза 7: Проверяем траекторию ===
        if (!CheckTrajectoryClearance(wallContactPoint, finalPullPosition))
            return LedgeDetectionResult.Invalid("Trajectory blocked");

        return LedgeDetectionResult.CreateValid(
            wallContactPoint,
            ledgeTopPoint,
            wallNormal,
            topSurfaceNormal,
            ledgeHeight,
            distanceToLedge,
            finalPullPosition,
            true,
            true
        );
    }

    private Vector3 CalculateFinalPosition(Vector3 ledgeTopPoint, Vector3 topSurfaceNormal)
    {
        if (_body is null || _effectiveConfig is null)
            return ledgeTopPoint;

        // Конечная позиция немного отодвинута от края
        Vector3 offset = topSurfaceNormal * _effectiveConfig.CharacterClearanceMargin;
        Vector3 finalPos = ledgeTopPoint + offset;

        // Поднимаем на высоту капсулы
        finalPos.Y += 0.9f; // Half capsule height

        return finalPos;
    }

    private bool CheckCharacterClearance(Vector3 targetPosition)
    {
        if (_clearanceCast is null || _body is null || _effectiveConfig is null)
            return false;

        _clearanceCast.GlobalPosition = targetPosition;
        _clearanceCast.TargetPosition = Vector3.Zero;
        _clearanceCast.ForceUpdateTransform();

        // Проверяем несколько позиций вокруг целевой точки
        int checks = 5;
        for (int i = 0; i < checks; i++)
        {
            float t = (float)i / (checks - 1);
            Vector3 checkPos = _body.GlobalPosition.Lerp(targetPosition, t);

            _clearanceCast.GlobalPosition = checkPos;
            _clearanceCast.ForceUpdateTransform();

            if (_clearanceCast.IsColliding())
            {
                // Разрешаем коллизию с платформой, на которую забираемся
                // Но не разрешаем с другими препятствиями
                var collider = _clearanceCast.GetCollider(0);
                if (collider is not StaticBody3D)
                    return false;
            }
        }

        return true;
    }

    private bool CheckTrajectoryClearance(Vector3 start, Vector3 end)
    {
        if (_trajectoryRay is null || _body is null)
            return false;

        Vector3 direction = (end - start).Normalized();
        float distance = (end - start).Length();

        // Проверяем несколько точек вдоль траектории
        int steps = 10;
        for (int i = 1; i < steps; i++)
        {
            float t = (float)i / steps;
            Vector3 checkPoint = start.Lerp(end, t);

            _trajectoryRay.GlobalPosition = _body.GlobalPosition;
            _trajectoryRay.TargetPosition = checkPoint - _body.GlobalPosition;
            _trajectoryRay.ForceRaycastUpdate();

            if (_trajectoryRay.IsColliding())
            {
                // Разрешаем небольшое пересечение с конечной платформой
                if (t > 0.95f)
                    continue;
                return false;
            }
        }

        return true;
    }

    public void UpdateConfig(LedgeTraversalConfig config)
    {
        _effectiveConfig = config;
    }

    public void Cleanup()
    {
        if (_forwardRay is not null)
        {
            _forwardRay.QueueFree();
            _forwardRay = null;
        }
        if (_topRay is not null)
        {
            _topRay.QueueFree();
            _topRay = null;
        }
        if (_trajectoryRay is not null)
        {
            _trajectoryRay.QueueFree();
            _trajectoryRay = null;
        }
        if (_clearanceCast is not null)
        {
            _clearanceCast.QueueFree();
            _clearanceCast = null;
        }
    }
}
