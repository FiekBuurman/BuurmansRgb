namespace BuurmansRgb.Contracts;

// A WLED the user added on Apparaten (IEngineApi.GetWledDevicesAsync), reachable or not. Host is
// the address it was added by; Id is its device id (DeviceInfo.Id) once it answered, else null.
// Name and LedCount are what it told last, or its address and 0 when it never answered.
public sealed record WledDeviceInfo(string Host, string? Id, string Name, int LedCount, bool IsReachable);
