namespace NotchBot.Core.Eyes;

public sealed class SpringValue
{
    private readonly double _stiffness;
    private readonly double _damping;

    public double Value { get; private set; }
    public double Velocity { get; private set; }
    public double Target { get; set; }

    public bool IsSettled =>
        Math.Abs(Target - Value) < 0.01 && Math.Abs(Velocity) < 0.05;

    public SpringValue(double initial, double stiffness = 260.0, double damping = 22.0)
    {
        Value = initial;
        Target = initial;
        _stiffness = stiffness;
        _damping = damping;
    }

    public void Snap(double value)
    {
        Value = value;
        Target = value;
        Velocity = 0.0;
    }

    public double Step(double deltaSeconds)
    {
        if (deltaSeconds <= 0.0)
        {
            return Value;
        }

        var dt = Math.Min(deltaSeconds, 0.05);
        var displacement = Value - Target;
        var force = -_stiffness * displacement - _damping * Velocity;
        Velocity += force * dt;
        Value += Velocity * dt;

        if (IsSettled)
        {
            Value = Target;
            Velocity = 0.0;
        }

        return Value;
    }
}
