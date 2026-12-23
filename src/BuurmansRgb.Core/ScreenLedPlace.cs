namespace BuurmansRgb.Core;

// The part of a side an LED covers, going clockwise from 0 at the start of the side to 1 at its end.
public readonly record struct ScreenLedPlace(ScreenSide Side, double From, double To);
