using Godot;

namespace Ascend.Player;

public partial class PlayerTraversal : Node
{
    [Signal] public delegate void StateChangedEventHandler(Variant newState);
    [Signal] public delegate void LedgeCaughtEventHandler();
    [Signal] public delegate void PullUpStartedEventHandler();
    [Signal] public delegate void PullUpCompletedEventHandler();
    [Signal] public delegate void TraversalCancelledEventHandler();

    private CharacterBody3D? _body;
    private Node3D? _head;
    private Camera3D? _camera;
    private PlayerMovement? _movement;
    private PlayerHealth? _health;
    private LedgeTraversalConfig? _config;
    private LedgeDetector? _detector;

    private LedgeTraversalState _state = LedgeTraversalState.None;
    private LedgeDetectionResult? _currentLedge;
    private float _stateTimer;
    private Vector3 _startPosition;
    private Vector3 _targetPosition;
    private float _pullProgress;
    private bool _wasJumpHeld;

    public LedgeTraversalState State => _state;
    public LedgeDetectionResult? CurrentLedge => _currentLedge;
    public bool IsInitialized { get; private set; }
    public bool IsTraversing => _state != LedgeTraversalState.None;
    public bool BlocksMovement => _state is
        LedgeTraversalState.Catching or
        LedgeTraversalState.Hanging or
        LedgeTraversalState.PullingUp or
        LedgeTraversalState.Recovering;
    public int DetectorCount => _detector is null || !IsInstanceValid(_detector) ? 0 : 1;

    public void Initialize(
        CharacterBody3D body,
        Node3D head,
        Camera3D camera,
        PlayerMovement movement,
        PlayerHealth health,
        LedgeTraversalConfig config)
    {
        _body = body;
        _head = head;
        _camera = camera;
        _movement = movement;
        _health = health;
        _config = config;

        if (_detector is null || !IsInstanceValid(_detector))
        {
            _detector = new LedgeDetector { Name = "LedgeDetector" };
            AddChild(_detector);
        }
        _detector.Initialize(body, head, config);
        IsInitialized = true;
        ResetTraversal(false);
    }

    public override void _Ready()
    {
        if (_config is null)
            _config = GD.Load<LedgeTraversalConfig>("res://data/player/LedgeTraversalConfig.tres");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInitialized || _body is null || _movement is null || _config is null || _health is null) return;
        if (_health.IsDead || _body.GlobalPosition.Y < -20f)
        {
            ResetTraversal();
            return;
        }

        float dt = (float)delta;

        // Обновляем таймер состояния
        if (_stateTimer > 0)
            _stateTimer -= dt;

        // Машина состояний
        switch (_state)
        {
            case LedgeTraversalState.None:
                UpdateNoneState(dt);
                break;

            case LedgeTraversalState.Candidate:
                UpdateCandidateState(dt);
                break;

            case LedgeTraversalState.Catching:
                UpdateCatchingState(dt);
                break;

            case LedgeTraversalState.Hanging:
                UpdateHangingState(dt);
                break;

            case LedgeTraversalState.PullingUp:
                UpdatePullingUpState(dt);
                break;

            case LedgeTraversalState.Recovering:
                UpdateRecoveringState(dt);
                break;
        }
    }

    private void UpdateNoneState(float dt)
    {
        if (_body is null || _config is null) return;

        // Проверяем возможность детекции края
        if (_body.IsOnFloor()) return;

        // Проверяем удержание jump для детекции
        bool jumpHeld = Input.IsActionPressed("jump");

        if (jumpHeld && _detector is not null)
        {
            var result = _detector.DetectLedge();
            if (result.IsValid)
            {
                _currentLedge = result;
                SetState(LedgeTraversalState.Candidate);
            }
        }
    }

    private void UpdateCandidateState(float dt)
    {
        if (_body is null || _config is null || _currentLedge is null) return;

        // Проверяем что край всё ещё валиден
        var result = _detector.DetectLedge();
        if (!result.IsValid)
        {
            SetState(LedgeTraversalState.None);
            return;
        }

        _currentLedge = result;

        // Если удерживается jump и требуется - переходим в Catching
        bool jumpHeld = Input.IsActionPressed("jump");
        if (_config.RequireJumpHeldToCatch && !jumpHeld)
        {
            SetState(LedgeTraversalState.None);
            return;
        }

        // Переходим в Catching
        _startPosition = _body.GlobalPosition;
        _stateTimer = _config.CatchDuration;
        SetState(LedgeTraversalState.Catching);
        EmitSignal(SignalName.LedgeCaught);
    }

    private void UpdateCatchingState(float dt)
    {
        if (_body is null || _config is null || _currentLedge is null) return;

        // Если время истекло или игрок отпустил jump - переходим в Hanging
        if (_stateTimer <= 0 || !Input.IsActionPressed("jump"))
        {
            // Проверяем валидность края ещё раз
            var result = _detector.DetectLedge();
            if (!result.IsValid)
            {
                ResetTraversal();
                return;
            }

            _currentLedge = result;

            // Если AutoPullUp - сразу начинаем подтягивание
            if (_config.AutoPullUp)
            {
                StartPullUp();
            }
            else
            {
                // Ждём нажатия jump или движения вперёд
                SetState(LedgeTraversalState.Hanging);
            }
        }
    }

    private void UpdateHangingState(float dt)
    {
        if (_body is null || _config is null || _currentLedge is null) return;

        // Проверяем валидность края
        var result = _detector.DetectLedge();
        if (!result.IsValid)
        {
            ResetTraversal();
            return;
        }

        _currentLedge = result;

        // Если игрок отпустил jump - сбрасываем
        if (!Input.IsActionPressed("jump") && !Input.IsActionPressed("move_forward"))
        {
            ResetTraversal();
            return;
        }

        // Если нажато движение вперёд или jump - начинаем подтягивание
        if (Input.IsActionJustPressed("jump") || Input.IsActionPressed("move_forward"))
        {
            StartPullUp();
        }
    }

    private void StartPullUp()
    {
        if (_body is null || _config is null || _currentLedge is null) return;

        _startPosition = _body.GlobalPosition;
        _targetPosition = _currentLedge.Value.FinalPullPosition;
        _pullProgress = 0f;
        _stateTimer = _config.PullVerticalDuration + _config.PullForwardDuration;

        SetState(LedgeTraversalState.PullingUp);
        EmitSignal(SignalName.PullUpStarted);
    }

    private void UpdatePullingUpState(float dt)
    {
        if (_body is null || _config is null || _currentLedge is null) return;

        // Проверяем валидность траектории
        var result = _detector.DetectLedge();
        if (!result.IsValid || !result.TrajectoryClear)
        {
            ResetTraversal();
            return;
        }

        _currentLedge = result;

        // Обновляем прогресс подтягивания
        float totalDuration = _config.PullVerticalDuration + _config.PullForwardDuration;
        _pullProgress = Mathf.Min(1f, _pullProgress + dt / totalDuration);

        // Вычисляем текущую позицию
        if (_pullProgress < _config.PullVerticalDuration / totalDuration)
        {
            // Фаза 1: Движение вверх
            float verticalProgress = _pullProgress / (_config.PullVerticalDuration / totalDuration);
            Vector3 currentPos = _startPosition.Lerp(
                new Vector3(_startPosition.X, _targetPosition.Y, _startPosition.Z),
                verticalProgress
            );
            _body.GlobalPosition = currentPos;
        }
        else
        {
            // Фаза 2: Движение вперёд
            float forwardProgress = (_pullProgress - _config.PullVerticalDuration / totalDuration) /
                (_config.PullForwardDuration / totalDuration);
            Vector3 currentPos = new Vector3(
                _startPosition.X, _targetPosition.Y, _startPosition.Z
            ).Lerp(_targetPosition, forwardProgress);
            _body.GlobalPosition = currentPos;
        }

        // Сбрасываем velocity
        _body.Velocity = Vector3.Zero;

        // Если подтягивание завершено
        if (_pullProgress >= 1f)
        {
            _body.GlobalPosition = _targetPosition;
            _body.Velocity = Vector3.Zero;

            // Небольшая коррекция позиции для устойчивости
            _body.GlobalPosition += new Vector3(0, 0.01f, 0);

            SetState(LedgeTraversalState.Recovering);
            EmitSignal(SignalName.PullUpCompleted);
        }
    }

    private void UpdateRecoveringState(float dt)
    {
        if (_body is null || _config is null) return;

        if (_stateTimer <= 0)
        {
            ResetTraversal();
        }
    }

    private void SetState(LedgeTraversalState newState)
    {
        if (_state == newState) return;

        var oldState = _state;
        _state = newState;

        switch (newState)
        {
            case LedgeTraversalState.Catching:
                _stateTimer = _config.CatchDuration;
                break;

            case LedgeTraversalState.Hanging:
                _stateTimer = 0f; // Без таймаута
                break;

            case LedgeTraversalState.PullingUp:
                _stateTimer = _config.PullVerticalDuration + _config.PullForwardDuration;
                break;

            case LedgeTraversalState.Recovering:
                _stateTimer = _config.RecoveryDuration;
                break;

            case LedgeTraversalState.None:
            case LedgeTraversalState.Candidate:
            default:
                _stateTimer = 0f;
                break;
        }

        EmitSignal(SignalName.StateChanged, (int)newState);

        // Отладочный вывод
        GD.Print($"Traversal state: {oldState} -> {newState}");
    }

    public void ResetTraversal(bool emitSignals = true)
    {
        bool stateChanged = _state != LedgeTraversalState.None;
        _state = LedgeTraversalState.None;
        _currentLedge = null;
        _stateTimer = 0f;
        _pullProgress = 0f;
        _startPosition = Vector3.Zero;
        _targetPosition = Vector3.Zero;

        if (!emitSignals) return;
        if (stateChanged) EmitSignal(SignalName.StateChanged, (int)LedgeTraversalState.None);
        EmitSignal(SignalName.TraversalCancelled);
    }

    public void CancelTraversal()
    {
        ResetTraversal();
    }

    public void ForceReset()
    {
        ResetTraversal();
    }

#if DEBUG
    public void DebugSetState(LedgeTraversalState state) => SetState(state);
#endif

    public override void _ExitTree()
    {
        ResetTraversal();
        Cleanup();
    }

    public void Cleanup()
    {
        IsInitialized = false;
        if (_detector is not null)
        {
            _detector.Cleanup();
            _detector.QueueFree();
            _detector = null;
        }
    }
}
