namespace Zinc;

/// <summary>Where a wrapping panel starts each row of its children.</summary>
public static class WrapRows
{
    /// <summary>
    /// How far past the panel's width a row may reach before its last child wraps, in DIPs. Layout rounds a panel's
    /// width to a whole pixel and keeps it as a float, so the width a panel is arranged with can be a hair under its
    /// children's total width from the measure pass. Without the slack, a row that fit during measure would wrap its last
    /// child during arrange, onto an extra row that the panel's measured height has no room for.
    /// </summary>
    public const double Slack = 0.5;

    /// <summary>
    /// The index of each row's first child, for children with these <paramref name="widths"/> and
    /// <paramref name="spacing"/> between them, in a panel <paramref name="available"/> wide. A child wider than the
    /// panel gets a row of its own.
    /// </summary>
    public static List<int> Starts(IReadOnlyList<double> widths, double spacing, double available)
    {
        var starts = new List<int>();
        var rowWidth = 0.0;
        for (var i = 0; i < widths.Count; i++)
        {
            var needed = i == 0 ? widths[i] : rowWidth + spacing + widths[i];
            if (i == 0 || needed > available + Slack)
            {
                starts.Add(i);
                needed = widths[i];
            }

            rowWidth = needed;
        }

        return starts;
    }
}
