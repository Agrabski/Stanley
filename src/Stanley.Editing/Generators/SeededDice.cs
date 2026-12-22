namespace Stanley.Editing;

/// <summary>
/// The chance in a generated drawing (docs/generators.md): a small hash, not <see cref="Random"/>,
/// so a seed draws the same thing on every platform for good. Each number is asked for by what
/// it's for - a part and an index - instead of being the next in a sequence, so one more branch
/// or window doesn't change every other one.
/// </summary>
internal readonly struct SeededDice(int seed)
{
    /// <summary>A number in [0, 1) for item <paramref name="index"/> of <paramref name="part"/>.</summary>
    public double At(int part, int index = 0)
    {
        unchecked
        {
            var h = (uint)seed * 2654435761u + (uint)part * 668265263u + (uint)index * 374761393u + 0x9e3779b9u;
            h = (h ^ (h >> 15)) * 2246822519u;
            h = (h ^ (h >> 13)) * 3266489917u;
            h = (h ^ (h >> 16)) * 2246822519u;
            h ^= h >> 15;
            return h / 4294967296.0;
        }
    }

    public double Between(double low, double high, int part, int index = 0) => low + (high - low) * At(part, index);

    /// <summary>A whole number from <paramref name="low"/> to <paramref name="high"/>, both included.</summary>
    public int Whole(int low, int high, int part, int index = 0) => low + (int)(At(part, index) * (high - low + 1));

    public bool Chance(double chance, int part, int index = 0) => At(part, index) < chance;

    public T Pick<T>(IReadOnlyList<T> choices, int part, int index = 0) => choices[(int)(At(part, index) * choices.Count)];
}
