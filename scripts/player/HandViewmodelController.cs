using System.Collections.Generic;
using Godot;

namespace Ascend.Player;

public partial class HandViewmodelController : Control
{
    [Export] public new bool Visible { get; set; } = true;
    [Export] public bool DebugEnabled { get; set; }
    [Export] public float AnimationFps { get; set; } = 30f;

    private const int AtlasColumns = 4;
    private const int AtlasRows = 4;
    private const int CellPixels = 512;
    private const string ManifestPath = "res://assets/viewmodel/hands/manifests/hand_atlas_manifest.json";

    private TextureRect? _leftHand;
    private TextureRect? _rightHand;
    private Timer? _animationTimer;
    private PlayerTraversal? _traversal;
    private readonly Dictionary<string, Texture2D> _textureCache = new();
    private readonly Dictionary<HandAnimationState, HandAnimationDefinition> _animations = new();
    private HandAnimationState _currentState = HandAnimationState.Idle;
    private int _currentFrame;
    private float _animationTime;
    private HandAnimationDefinition? _currentAnimation;
    private bool _hasAnimationState;
    private bool _independentHandMode;

    public HandAnimationState CurrentState => _currentState;
    public HandAnimationState LeftState { get; private set; } = HandAnimationState.Idle;
    public HandAnimationState RightState { get; private set; } = HandAnimationState.Idle;
    public int CurrentFrame => _currentFrame;
    public bool ManifestLoaded { get; private set; }
    public bool IdleRendered => _currentAnimation is not null && _currentState == HandAnimationState.Idle && _rightHand?.Texture is not null;
    public string LastAssetError { get; private set; } = string.Empty;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetupUI();
        LoadAnimationsFromManifest();
        SetupAnimationTimer();
        SetAnimationState(HandAnimationState.Idle, true);
    }

    private void SetupUI()
    {
        var leftContainer = CreateHandContainer("LeftHandContainer", -456, 56);
        _leftHand = CreateHandTexture("LeftHand", true);
        leftContainer.AddChild(_leftHand);

        var rightContainer = CreateHandContainer("RightHandContainer", -56, 456);
        _rightHand = CreateHandTexture("RightHand", false);
        rightContainer.AddChild(_rightHand);
        UpdateVisibility();
    }

    private Control CreateHandContainer(string name, float left, float right)
    {
        var container = new Control
        {
            Name = name,
            AnchorLeft = 0.5f,
            AnchorTop = 1f,
            OffsetLeft = left,
            OffsetTop = -CellPixels,
            OffsetRight = right,
            OffsetBottom = 0,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(container);
        return container;
    }

    private static TextureRect CreateHandTexture(string name, bool flipH) => new()
    {
        Name = name,
        Size = new Vector2(CellPixels, CellPixels),
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        MouseFilter = MouseFilterEnum.Ignore,
        FlipH = flipH
    };

    private void SetupAnimationTimer()
    {
        _animationTimer = new Timer
        {
            Name = "AnimationTimer",
            WaitTime = 1f / Mathf.Max(1f, AnimationFps),
            Autostart = true
        };
        _animationTimer.Timeout += OnAnimationTick;
        AddChild(_animationTimer);
    }

    private void LoadAnimationsFromManifest()
    {
        if (!ResourceLoader.Exists(ManifestPath))
        {
            ReportAssetError($"Hand manifest missing: manifest={ManifestPath}");
            return;
        }

        using FileAccess? file = FileAccess.Open(ManifestPath, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            ReportAssetError($"Hand manifest cannot open: manifest={ManifestPath}");
            return;
        }

        Variant parsed = Json.ParseString(file.GetAsText());
        if (parsed.VariantType != Variant.Type.Dictionary)
        {
            ReportAssetError($"Hand manifest is not a dictionary: manifest={ManifestPath}");
            return;
        }

        var manifest = parsed.AsGodotDictionary();
        if (!manifest.ContainsKey("states"))
        {
            ReportAssetError($"Hand manifest has no states: manifest={ManifestPath}");
            return;
        }

        foreach (Variant stateData in manifest["states"].AsGodotArray())
        {
            if (stateData.VariantType != Variant.Type.Dictionary) continue;
            var stateDict = stateData.AsGodotDictionary();
            string stateName = stateDict.GetValueOrDefault("state", "").AsString();
            if (!System.Enum.TryParse(stateName, out HandAnimationState state)) continue;

            var animation = new HandAnimationDefinition
            {
                Name = stateName,
                State = state,
                Status = ParseStatus(stateDict.GetValueOrDefault("status", "MISSING").AsString()),
                AtlasId = stateDict.GetValueOrDefault("source", "").AsString(),
                FrameRate = Mathf.Max(1f, (float)stateDict.GetValueOrDefault("assumedFps", 30.0).AsDouble())
            };
            if (stateDict.ContainsKey("frameRange"))
            {
                var range = stateDict["frameRange"].AsGodotArray();
                if (range.Count >= 2)
                {
                    animation.StartFrame = (int)range[0];
                    animation.EndFrame = (int)range[1];
                }
            }
            _animations[state] = animation;
        }

        ManifestLoaded = _animations.Count > 0;
        SetupFallbackAnimations();
    }

    private static AnimationStatus ParseStatus(string status) => status switch
    {
        "READY" => AnimationStatus.READY,
        "PARTIAL" => AnimationStatus.PARTIAL,
        _ => AnimationStatus.MISSING
    };

    private void SetupFallbackAnimations()
    {
        AddFallback(HandAnimationState.LedgeReach, HandAnimationState.Reach);
        AddFallback(HandAnimationState.LedgeGrab, HandAnimationState.Grab);
        AddFallback(HandAnimationState.LedgePull, HandAnimationState.Grab);
    }

    private void AddFallback(HandAnimationState target, HandAnimationState fallback)
    {
        if (_animations.ContainsKey(target)) return;
        if (_animations.TryGetValue(fallback, out var source))
        {
            _animations[target] = new HandAnimationDefinition
            {
                Name = target.ToString(),
                State = target,
                AtlasId = source.AtlasId,
                StartFrame = source.StartFrame,
                EndFrame = source.EndFrame,
                FrameRate = source.FrameRate,
                Loop = source.Loop,
                Status = AnimationStatus.PARTIAL
            };
        }
        else
        {
            _animations[target] = new HandAnimationDefinition { Name = target.ToString(), State = target, Status = AnimationStatus.MISSING };
        }
    }

    public void Initialize(PlayerTraversal traversal, PlayerMovement movement)
    {
        if (_traversal is not null) return;
        _traversal = traversal;
        _traversal.StateChanged += OnTraversalStateChanged;
        _traversal.LedgeCaught += OnLedgeCaught;
        _traversal.PullUpStarted += OnPullUpStarted;
        _traversal.PullUpCompleted += OnPullUpCompleted;
        _traversal.TraversalCancelled += OnTraversalCancelled;
        UpdateAnimationStateFromTraversal(traversal.State);
    }

    private void OnTraversalStateChanged(Variant newState)
    {
        if (newState.VariantType == Variant.Type.Int)
            UpdateAnimationStateFromTraversal((LedgeTraversalState)(int)newState.AsInt32());
    }

    private void OnLedgeCaught() => SetAnimationState(HandAnimationState.LedgeReach);
    private void OnPullUpStarted() => SetAnimationState(HandAnimationState.LedgePull);
    private void OnPullUpCompleted() => SetAnimationState(HandAnimationState.Idle);
    private void OnTraversalCancelled() => SetAnimationState(HandAnimationState.Idle);

    private void UpdateAnimationStateFromTraversal(LedgeTraversalState state) => SetAnimationState(state switch
    {
        LedgeTraversalState.None => HandAnimationState.Idle,
        LedgeTraversalState.Candidate => HandAnimationState.Reach,
        LedgeTraversalState.Catching => HandAnimationState.LedgeReach,
        LedgeTraversalState.Hanging => HandAnimationState.LedgeGrab,
        LedgeTraversalState.PullingUp => HandAnimationState.LedgePull,
        LedgeTraversalState.Recovering => HandAnimationState.Return,
        _ => HandAnimationState.Idle
    });

    public void SetHandAnimationState(HandSide side, HandGrabState state)
    {
        HandAnimationState mapped = state switch
        {
            HandGrabState.Searching => HandAnimationState.Reach,
            HandGrabState.Attaching => HandAnimationState.Contact,
            HandGrabState.Holding => HandAnimationState.Hold,
            HandGrabState.Releasing => HandAnimationState.Release,
            _ => HandAnimationState.Idle
        };
        _independentHandMode = true;
        if (side == HandSide.Left) LeftState = mapped;
        else RightState = mapped;
        UpdateHandTextures();
    }

    public void SetAnimationState(HandAnimationState state, bool force = false)
    {
        if (!force && _hasAnimationState && _currentState == state) return;
        _hasAnimationState = true;
        _currentState = state;
        _animationTime = 0f;

        if (!_animations.TryGetValue(state, out var animation))
        {
            ReportAssetError($"Hand state missing: manifest={ManifestPath} state={state}");
            HideHands();
            return;
        }

        _currentAnimation = animation;
        if (animation.Status == AnimationStatus.MISSING || string.IsNullOrEmpty(animation.AtlasId))
        {
            ReportAssetError($"Hand state has no usable atlas: manifest={ManifestPath} state={state} atlas={animation.AtlasId} frameRange={animation.StartFrame}..{animation.EndFrame}");
            HideHands();
            return;
        }

        ShowHands();
        UpdateHandTextures();
    }

    private void OnAnimationTick()
    {
        if (_currentAnimation is null || _animationTimer is null) return;
        _animationTime += (float)_animationTimer.WaitTime;
        if (_currentAnimation.Loop) _animationTime %= _currentAnimation.Duration;
        else if (_animationTime > _currentAnimation.Duration) _animationTime = _currentAnimation.Duration;
        UpdateHandTextures();
    }

    private void UpdateHandTextures()
    {
        if (_leftHand is null || _rightHand is null) return;
        if (_independentHandMode)
        {
            UpdateHandTexture(_leftHand, LeftState);
            UpdateHandTexture(_rightHand, RightState);
            return;
        }
        if (_currentAnimation is null) return;
        int frame = _currentAnimation.GetFrameAtTime(_animationTime);
        if (!TryCreateRegion(_currentAnimation, frame, out AtlasTexture? region)) return;
        _currentFrame = frame;
        _rightHand.Texture = region;
        _leftHand.Texture = region;
    }

    private void UpdateHandTexture(TextureRect hand, HandAnimationState state)
    {
        if (!_animations.TryGetValue(state, out HandAnimationDefinition? animation) || animation.Status == AnimationStatus.MISSING)
        {
            if (!_animations.TryGetValue(HandAnimationState.Idle, out animation)) return;
        }
        int frame = state switch
        {
            HandAnimationState.Reach or HandAnimationState.Contact or HandAnimationState.Hold => animation.EndFrame,
            HandAnimationState.Release => animation.StartFrame,
            _ => animation.StartFrame
        };
        if (TryCreateRegion(animation, frame, out AtlasTexture? region)) hand.Texture = region;
    }

    private bool TryCreateRegion(HandAnimationDefinition animation, int frame, out AtlasTexture? region)
    {
        region = null;
        Texture2D? atlas = GetAtlasTexture(animation.AtlasId);
        if (atlas is null) return false;
        if (frame < 0 || frame >= AtlasColumns * AtlasRows || atlas.GetWidth() < AtlasColumns * CellPixels || atlas.GetHeight() < AtlasRows * CellPixels)
        {
            ReportAssetError($"Hand frame outside atlas: manifest={ManifestPath} state={animation.State} atlas={animation.AtlasId} frameRange={animation.StartFrame}..{animation.EndFrame} frame={frame} texture={atlas.GetWidth()}x{atlas.GetHeight()}");
            return false;
        }
        int row = frame / AtlasColumns;
        int column = frame % AtlasColumns;
        region = new AtlasTexture { Atlas = atlas, Region = new Rect2(column * CellPixels, row * CellPixels, CellPixels, CellPixels) };
        return true;
    }

    private Texture2D? GetAtlasTexture(string atlasId)
    {
        if (_textureCache.TryGetValue(atlasId, out var cached)) return cached;
        string path = ResolveAtlasPath(atlasId);
        if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path))
        {
            ReportAssetError($"Hand atlas missing: manifest={ManifestPath} atlas={atlasId} path={path} state={_currentState} frameRange={_currentAnimation?.StartFrame}..{_currentAnimation?.EndFrame}");
            return null;
        }

        Texture2D? texture = ResourceLoader.Load<Texture2D>(path);
        if (texture is null)
        {
            ReportAssetError($"Hand atlas failed to load: manifest={ManifestPath} atlas={atlasId} path={path} state={_currentState} frameRange={_currentAnimation?.StartFrame}..{_currentAnimation?.EndFrame}");
            return null;
        }
        _textureCache[atlasId] = texture;
        return texture;
    }

    public static string ResolveAtlasPath(string atlasId) => atlasId switch
    {
        "searchV5" => "res://assets/viewmodel/hands/atlases/v5/search/search-enter-v5-atlas.png",
        "normalAttachV5" => "res://assets/viewmodel/hands/atlases/v5/normal-attach/normal-attach-v5-atlas.png",
        "gripPullReleaseV5" => "res://assets/viewmodel/hands/atlases/v5/grip-pull-release/grip-pull-release-v5-atlas.png",
        "nailAttachV5" => "res://assets/viewmodel/hands/atlases/v5/nail-attach/nail-attach-v5-atlas.png",
        "nailHoldReleaseV5" => "res://assets/viewmodel/hands/atlases/v5/nail-hold-release/nail-hold-release-v5-atlas.png",
        _ => string.Empty
    };

    private void ReportAssetError(string message)
    {
        LastAssetError = message;
        GD.PrintErr(message);
    }

    public void ShowHands()
    {
        if (_leftHand is not null) _leftHand.Visible = Visible;
        if (_rightHand is not null) _rightHand.Visible = Visible;
    }

    public void HideHands()
    {
        if (_leftHand is not null) _leftHand.Visible = false;
        if (_rightHand is not null) _rightHand.Visible = false;
    }

    public void UpdateVisibility()
    {
        if (!Visible) HideHands();
        else if (_currentAnimation?.Status != AnimationStatus.MISSING) ShowHands();
    }

    public void ToggleVisibility()
    {
        Visible = !Visible;
        UpdateVisibility();
    }

    public override void _ExitTree()
    {
        if (_traversal is not null)
        {
            _traversal.StateChanged -= OnTraversalStateChanged;
            _traversal.LedgeCaught -= OnLedgeCaught;
            _traversal.PullUpStarted -= OnPullUpStarted;
            _traversal.PullUpCompleted -= OnPullUpCompleted;
            _traversal.TraversalCancelled -= OnTraversalCancelled;
        }
        _textureCache.Clear();
    }
}
