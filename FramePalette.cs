using System.Drawing;

internal static class FramePalette
{
    private static readonly Color[] Colors =
    {
        Color.FromArgb(93, 132, 177),
        Color.FromArgb(198, 139, 97),
        Color.FromArgb(83, 156, 144),
        Color.FromArgb(154, 123, 169),
        Color.FromArgb(129, 152, 101),
        Color.FromArgb(190, 120, 137)
    };

    private static readonly string[] Names = { "雾蓝", "陶橙", "灰青", "灰紫", "苔绿", "灰玫瑰" };

    public static int Count { get { return Colors.Length; } }

    public static Color Start(int index)
    {
        return Colors[index];
    }

    public static Color End(int index)
    {
        return Colors[(index + 1) % Count];
    }

    public static string Name(int index)
    {
        return Names[index] + " → " + Names[(index + 1) % Count];
    }
}
