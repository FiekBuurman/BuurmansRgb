namespace BuurmansRgb.UI.Services;

// The big number on every monitor of "Monitoren herkennen".
public interface IMonitorNumbers
{
    // The first monitor gets number 1. The numbers go away by themselves.
    void Show(IReadOnlyList<string> monitorIds);
}
