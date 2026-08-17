using Godot;

namespace Ascend.Player;

public partial class PlayerHealth : Node
{
    [Signal] public delegate void HealthChangedEventHandler(float current, float maximum);
    [Signal] public delegate void DiedEventHandler(string reason);
    [Export] public float MaximumHealth { get; set; } = 100f;
    public float CurrentHealth { get; private set; } = 100f;
    public bool IsDead { get; private set; }

    public override void _Ready() => ResetForRun();

    public void ResetForRun()
    {
        IsDead = false;
        CurrentHealth = MaximumHealth;
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaximumHealth);
    }

    public void RestoreFromRun(float health)
    {
        IsDead = false;
        CurrentHealth = Mathf.Clamp(health, 0f, MaximumHealth);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaximumHealth);
    }

    public void Damage(float amount, string reason = "Damage")
    {
        if (IsDead || amount <= 0) return;
        CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaximumHealth);
        if (CurrentHealth <= 0)
        {
            IsDead = true;
            EmitSignal(SignalName.Died, reason);
        }
    }

    public float Heal(float amount)
    {
        if (IsDead || amount <= 0) return 0;
        float before = CurrentHealth;
        CurrentHealth = Mathf.Min(MaximumHealth, CurrentHealth + amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaximumHealth);
        return CurrentHealth - before;
    }
}
