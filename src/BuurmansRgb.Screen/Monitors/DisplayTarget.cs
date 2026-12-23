namespace BuurmansRgb.Screen.Monitors;

public sealed record DisplayTarget(string DevicePath, string? Name, string GdiDeviceName, bool IsMain, bool IsBuiltIn);
