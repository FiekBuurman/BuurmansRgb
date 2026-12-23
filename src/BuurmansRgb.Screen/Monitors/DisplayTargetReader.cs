using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;

namespace BuurmansRgb.Screen.Monitors;

public static unsafe class DisplayTargetReader
{
    private const int MaximumAttempts = 3;

    public static DisplayTarget? FindTarget(string devicePath)
    {
        foreach (var target in GetTargets() ?? [])
        {
            if (string.Equals(target.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase))
            {
                return target;
            }
        }

        return null;
    }

    // Null when Windows does not tell, which is something else than no monitors.
    public static IReadOnlyList<DisplayTarget>? GetTargets()
    {
        if (!TryGetActivePaths(out var paths, out var modes))
        {
            return null;
        }

        var targets = new List<DisplayTarget>();
        foreach (var path in paths)
        {
            var gdiDeviceName = GetGdiDeviceName(path);
            var targetName = GetTargetName(path);
            if (gdiDeviceName is null || targetName is null)
            {
                continue;
            }

            var devicePath = targetName.Value.monitorDevicePath.ToString();
            if (string.IsNullOrEmpty(devicePath))
            {
                continue;
            }

            var name = targetName.Value.monitorFriendlyDeviceName.ToString();
            var readableName = string.IsNullOrWhiteSpace(name) ? null : name;
            targets.Add(new DisplayTarget(devicePath, readableName, gdiDeviceName, IsMain(path, modes), IsBuiltIn(targetName.Value)));
        }

        return targets;
    }

    private static bool TryGetActivePaths(out DISPLAYCONFIG_PATH_INFO[] paths, out DISPLAYCONFIG_MODE_INFO[] modes)
    {
        const QUERY_DISPLAY_CONFIG_FLAGS flags = QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS;
        paths = [];
        modes = [];

        // The number of paths can change between asking for the size and asking for the paths.
        for (var attempt = 0; attempt < MaximumAttempts; attempt++)
        {
            if (PInvoke.GetDisplayConfigBufferSizes(flags, out var pathCount, out var modeCount) != WIN32_ERROR.ERROR_SUCCESS)
            {
                return false;
            }

            paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            var result = PInvoke.QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes);
            if (result == WIN32_ERROR.ERROR_SUCCESS)
            {
                paths = paths[..(int)pathCount];
                modes = modes[..(int)modeCount];
                return true;
            }

            if (result != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
            {
                return false;
            }
        }

        return false;
    }

    // Windows always puts the main monitor at the origin of the desktop.
    private static bool IsMain(DISPLAYCONFIG_PATH_INFO path, DISPLAYCONFIG_MODE_INFO[] modes)
    {
        var modeIndex = path.sourceInfo.Anonymous.modeInfoIdx;
        if (modeIndex >= modes.Length)
        {
            return false;
        }

        var position = modes[modeIndex].Anonymous.sourceMode.position;
        return position.x == 0 && position.y == 0;
    }

    private static string? GetGdiDeviceName(DISPLAYCONFIG_PATH_INFO path)
    {
        var request = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
        request.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
        request.header.size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME);
        request.header.adapterId = path.sourceInfo.adapterId;
        request.header.id = path.sourceInfo.id;
        if (PInvoke.DisplayConfigGetDeviceInfo(&request.header) != 0)
        {
            return null;
        }

        return request.viewGdiDeviceName.ToString();
    }

    private static DISPLAYCONFIG_TARGET_DEVICE_NAME? GetTargetName(DISPLAYCONFIG_PATH_INFO path)
    {
        var request = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
        request.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
        request.header.size = (uint)sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME);
        request.header.adapterId = path.targetInfo.adapterId;
        request.header.id = path.targetInfo.id;
        if (PInvoke.DisplayConfigGetDeviceInfo(&request.header) != 0)
        {
            return null;
        }

        return request;
    }

    private static bool IsBuiltIn(DISPLAYCONFIG_TARGET_DEVICE_NAME target)
    {
        return target.outputTechnology
            is DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL
            or DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
            or DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_LVDS;
    }
}
