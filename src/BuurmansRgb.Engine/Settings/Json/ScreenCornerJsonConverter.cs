using BuurmansRgb.Core;

namespace BuurmansRgb.Engine.Settings;

// "startCorner" in settings.json: "bottomleft", "topleft", "topright" or "bottomright", in any case.
internal sealed class ScreenCornerJsonConverter() : LenientEnumJsonConverter<ScreenCorner>(ScreenCorner.BottomLeft);
