namespace BuurmansRgb.Engine.ScreenCapture;

internal interface IMonitorEvents
{
    // A monitor came or went, or its resolution or place changed.
    event Action? Changed;
}
