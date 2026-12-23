namespace BuurmansRgb.Screen.Monitors;

// In physical pixels of the desktop, whatever the scale of the monitor.
public sealed record DisplayArea(int X, int Y, int Width, int Height);
