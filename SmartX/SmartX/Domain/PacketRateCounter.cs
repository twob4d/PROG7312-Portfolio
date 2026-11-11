namespace SmartX.Domain;

public sealed class PacketRateCounter
{
    private readonly long[] _seconds = new long[60];
    private readonly int[] _counts = new int[60];
    public void Add(DateTimeOffset timestamp)
    {
        long second = timestamp.ToUnixTimeSeconds();
        int index = (int)(second % 60);
        if (_seconds[index] != second) { _seconds[index] = second; _counts[index] = 0; }
        _counts[index]++;
    }
    public int Count(DateTimeOffset now)
    {
        long second = now.ToUnixTimeSeconds();
        int count = 0;
        for (int i = 0; i < 60; i++)
            if (_seconds[i] <= second && _seconds[i] > second - 60) count += _counts[i];
        return count;
    }
}
