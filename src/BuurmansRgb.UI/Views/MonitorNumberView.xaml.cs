using System.Windows.Controls;

namespace BuurmansRgb.UI.Views;

public partial class MonitorNumberView : Border
{
    public MonitorNumberView(string number)
    {
        InitializeComponent();
        Number.Text = number;
    }
}
