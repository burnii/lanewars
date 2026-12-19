namespace LaneWars.Sim;

/// <summary>FNV-1a 64-bit accumulator used for the state checksum.</summary>
internal struct Checksum
{
    private ulong _hash;

    public static Checksum Create() => new() { _hash = 14695981039346656037UL };

    public void Add(int value)
    {
        unchecked
        {
            uint v = (uint)value;
            _hash = (_hash ^ (v & 0xFF)) * 1099511628211UL;
            _hash = (_hash ^ ((v >> 8) & 0xFF)) * 1099511628211UL;
            _hash = (_hash ^ ((v >> 16) & 0xFF)) * 1099511628211UL;
            _hash = (_hash ^ (v >> 24)) * 1099511628211UL;
        }
    }

    public void Add(bool value) => Add(value ? 1 : 0);

    public void Add(ulong value)
    {
        Add((int)(value & 0xFFFFFFFF));
        Add((int)(value >> 32));
    }

    public readonly ulong Value => _hash;
}
