namespace Kyberware.Cli.Output;

/// <summary>
/// Charts drawn with block characters, one cell per character: a sparkline of eight heights and a
/// horizontal bar with eighths of a cell. The callers draw them only in the table format on a
/// terminal; JSON, YAML and CSV carry the numbers.
/// </summary>
internal static class UnicodeChart
{
    /// <summary>The eight heights of a sparkline, lowest first.</summary>
    public const string Ticks = "▁▂▃▄▅▆▇█";

    /// <summary>The partial cells of a bar, one to seven eighths.</summary>
    private const string Eighths = "▏▎▍▌▋▊▉";

    /// <summary>The full cell of a bar.</summary>
    private const char FullBlock = '█';

    /// <summary>
    /// A sparkline of the last <paramref name="width"/> values, one character each: the smallest of them
    /// is <c>▁</c>, the largest <c>█</c>, the others in between in a straight line. When they are all equal
    /// every character is <c>▁</c> for zero and <c>▄</c> otherwise.
    /// </summary>
    /// <param name="values">The values, oldest first.</param>
    /// <param name="width">The most characters to draw.</param>
    /// <returns>The sparkline; empty for no values or a width of 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative.</exception>
    public static string Sparkline(IReadOnlyList<long> values, int width)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegative(width);

        int count = Math.Min(values.Count, width);
        if (count == 0)
        {
            return string.Empty;
        }

        int start = values.Count - count;
        long min = long.MaxValue;
        long max = long.MinValue;
        for (int i = start; i < values.Count; i++)
        {
            min = Math.Min(min, values[i]);
            max = Math.Max(max, values[i]);
        }

        char[] line = new char[count];
        if (min == max)
        {
            Array.Fill(line, min == 0 ? Ticks[0] : Ticks[3]);
            return new string(line);
        }

        decimal range = (decimal)max - min;
        for (int i = 0; i < count; i++)
        {
            decimal position = ((decimal)values[start + i] - min) * (Ticks.Length - 1) / range;
            int tick = (int)decimal.Round(position, MidpointRounding.AwayFromZero);
            line[i] = Ticks[Math.Clamp(tick, 0, Ticks.Length - 1)];
        }

        return new string(line);
    }

    /// <summary>
    /// A horizontal bar: <paramref name="share"/> of <paramref name="width"/> cells, as full blocks and
    /// at most one partial block of one to seven eighths, rounded to the nearest eighth.
    /// </summary>
    /// <param name="share">The share, from 0 to 1; values outside are clamped.</param>
    /// <param name="width">The cells of a full bar.</param>
    /// <returns>For example <c>██████▌</c>; empty for a share of 0 or a width of 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative.</exception>
    public static string Bar(decimal share, int width)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);

        decimal clamped = Math.Clamp(share, 0m, 1m);
        int eighths = (int)decimal.Round(clamped * width * 8, MidpointRounding.AwayFromZero);
        if (eighths == 0)
        {
            return string.Empty;
        }

        int full = eighths / 8;
        int rest = eighths % 8;
        return rest == 0 ? new string(FullBlock, full) : new string(FullBlock, full) + Eighths[rest - 1];
    }
}
