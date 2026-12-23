using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace BuurmansRgb.Providers.Wled;

internal sealed record WledInfo(string Name, string Mac, int LedCount, int UdpPort, string? Version)
{
    public const string IdPrefix = "wled:";

    private const string DefaultName = "WLED";
    private const int MacLength = 12;

    public string DeviceId => IdPrefix + Mac;

    public static bool TryParse(ReadOnlyMemory<byte> json, [NotNullWhen(true)] out WledInfo? info)
    {
        info = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !TryGetString(root, "mac", out var mac)
                || NormalizeMac(mac) is not { } normalizedMac
                || !root.TryGetProperty("leds", out var leds)
                || leds.ValueKind != JsonValueKind.Object
                || !TryGetInt(leds, "count", out var ledCount)
                || ledCount <= 0
                || ledCount > WledPacket.MaxLedCount)
            {
                return false;
            }

            var name = TryGetString(root, "name", out var given) && !string.IsNullOrWhiteSpace(given) ? given.Trim() : DefaultName;
            var udpPort = TryGetInt(root, "udpport", out var port) && port is > 0 and <= ushort.MaxValue ? port : WledPacket.DefaultPort;
            var version = TryGetString(root, "ver", out var ver) ? ver : null;
            info = new WledInfo(name, normalizedMac, ledCount, udpPort, version);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? NormalizeMac(string mac)
    {
        var digits = mac.Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
        return digits.Length == MacLength && digits.All(char.IsAsciiHexDigit) ? digits : null;
    }

    private static bool TryGetString(JsonElement element, string name, [NotNullWhen(true)] out string? value)
    {
        value = element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
        return value is not null;
    }

    private static bool TryGetInt(JsonElement element, string name, out int value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt32(out value);
    }
}
