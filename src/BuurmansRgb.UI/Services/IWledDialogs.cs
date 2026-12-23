using BuurmansRgb.UI.ViewModels;

namespace BuurmansRgb.UI.Services;

// The small window of "WLED toevoegen" on Apparaten (WledAddDialog). The window makes it
// (WindowDialogs); tests give a fake one that only remembers it was asked.
public interface IWledDialogs
{
    // Shows the window with add as its content, until the user closes it.
    void ShowAddWled(WledAddViewModel add);
}
