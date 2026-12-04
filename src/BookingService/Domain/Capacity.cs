namespace BookingService.Domain;

/// <summary>Kapacitet: how many members can have a reservation on one class session (GLOSSARY.md).</summary>
public readonly record struct Capacity
{
    /// <summary>The largest capacity a class session may have (#1206).</summary>
    public const int Max = 200;

    /// <summary>Creates a capacity from 1 to <see cref="Max"/>.</summary>
    /// <param name="value">How many members can have a reservation, 1 to 200.</param>
    public Capacity(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Max);
        Value = value;
    }

    /// <summary>How many members can have a reservation.</summary>
    public int Value { get; }
}
